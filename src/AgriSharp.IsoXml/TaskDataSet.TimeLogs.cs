using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// Opens a TimeLog of a task of the set: reads its header (<c>TLGnnnnn.XML</c>) and returns a reader over the
    /// records of its binary file (<c>TLGnnnnn.BIN</c>), e.g.
    /// <c>await using var reader = await set.OpenTimeLogAsync(timeLog); await foreach (var record in reader) { … }</c>.
    /// </summary>
    /// <param name="timeLog">A TimeLog of a task in <see cref="TaskData"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The reader, for one pass over the records. Problems in the header that still allow reading the records are listed
    /// in its <see cref="IsoXmlResult.Diagnostics"/>; <see cref="TimeLogReader.ThrowIfErrors"/> refuses errors among
    /// them. The reader reads the binary file as the set holds it when the enumeration starts.
    /// </returns>
    /// <remarks>
    /// In a set of version 1 or 2, neither of which the library supports, the records are read with every position field
    /// if the header gives fixed values for the time and position but the first record shows that they hold their own
    /// (<see cref="IsoXmlDiagnostics.TimeLogHeaderNotFollowed"/>).
    /// </remarks>
    /// <exception cref="ArgumentException">The TimeLog is not part of the set.</exception>
    /// <exception cref="IsoXmlFormatException">
    /// The TimeLog has no file name or no type; its type is not 1 (binary), the only one the standard defines; the set
    /// lacks the header or the binary file, or one is not available; or the header does not describe the records: it
    /// is not XML, nests elements more than 256 levels deep, its root is not TIM, or it logs a position field the
    /// standard does not define; or the binary file is damaged, if it is needed to tell what the records hold.
    /// </exception>
    /// <exception cref="IsoXmlLimitExceededException">The header is larger than <see cref="LoadOptions.MaxSetSize"/>.</exception>
    /// <exception cref="IOException">The header, or the binary file if it is needed to tell what the records hold, cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">One of these files cannot be read, as access to it is denied.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    public async Task<TimeLogReader> OpenTimeLogAsync(IsoTimeLog timeLog, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(timeLog);
        if (!timeLog.IsDescendantOf(TaskData))
        {
            throw new ArgumentException("The TimeLog is not part of the set's task data.", nameof(timeLog));
        }

        if (timeLog.FileName.Length == 0)
        {
            throw new IsoXmlFormatException("The TimeLog has no file name.", Locator()(timeLog));
        }

        if (!timeLog.HasType)
        {
            throw new IsoXmlFormatException($"The TimeLog '{timeLog.FileName}' has no type.", Locator()(timeLog));
        }

        if (timeLog.Type != IsoTimeLogType.Binary)
        {
            throw new IsoXmlFormatException(
                $"The TimeLog '{timeLog.FileName}' has the type {(byte)timeLog.Type}; the standard defines only type 1 (binary).",
                Locator()(timeLog));
        }

        var headerFile = TimeLogFile(timeLog.FileName + ".XML");
        var binaryName = timeLog.FileName + ".BIN";
        var binary = TimeLogFile(binaryName);
        var binaryPath = TaskDataFolder + binary.RelativePath;
        var binaryLength = Describe(binary).Length;
        var (header, diagnostics) = await ReadTimeLogHeaderAsync(headerFile, session: null, subject: null, cancellationToken).ConfigureAwait(false);
        if (header.StatesTimeAndPosition
            && (int)TaskData.VersionMajor is 1 or 2
            && await StartsWithEveryFieldAsync(binary, header, cancellationToken).ConfigureAwait(false))
        {
            header = header.WithEveryFieldLogged();
            var headerPath = TaskDataFolder + headerFile.RelativePath;
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.TimeLogHeaderNotFollowed, new DiagnosticLocation(headerPath), headerPath, (int)TaskData.VersionMajor));
        }

        return new TimeLogReader(
            timeLog.FileName,
            header,
            diagnostics.AsReadOnly(),
            binaryPath,
            binaryLength,
            token => OpenContentAsync(TimeLogFile(binaryName), session: null, budget: null, token));
    }

    /// <summary>
    /// Reads the headers of TimeLogs of the set, without their binary files: what each records, such as the device
    /// elements whose values are logged; e.g.
    /// <c>await foreach (var read in set.ReadTimeLogHeadersAsync(task.TimeLogs)) { if (read.Header is { } header) { … } }</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The headers are read in one pass over the set's source, which for many TimeLogs in a zip file costs far less than
    /// opening each with <see cref="OpenTimeLogAsync"/>. A TimeLog whose binary file is missing still gives its header.
    /// Each header is read as the set holds it when its result is produced.
    /// </para>
    /// <para>
    /// A header that cannot be read gives a result without a header, and reading goes on with the next TimeLog. Its
    /// diagnostics say why, as <see cref="ValidateAsync"/> reports it: a header the set does not contain
    /// (<see cref="IsoXmlDiagnostics.ReferencedFileMissing"/>) or cannot use (<see cref="IsoXmlDiagnostics.FileUnavailable"/>),
    /// or one that cannot be read or does not describe the records (<see cref="IsoXmlDiagnostics.TimeLogHeaderNotRead"/>,
    /// also for a TimeLog of a type other than 1). A TimeLog without its file name or type gives
    /// <see cref="IsoXmlDiagnostics.MissingRequiredAttribute"/>. Problems in a header that can be read are listed with it,
    /// as in <see cref="TimeLogReader"/>. As no binary file is read, a header that <see cref="OpenTimeLogAsync"/> does
    /// not follow (<see cref="IsoXmlDiagnostics.TimeLogHeaderNotFollowed"/>) is given as it is written.
    /// </para>
    /// <para>
    /// Reading the content the set holds in memory, such as a set loaded with <see cref="LoadOptions.Detach"/> or from a
    /// stream that cannot seek, does not yield to other work; in a single-threaded app, pause now and then while
    /// enumerating, as for the records of a TimeLog. While the enumeration runs, a set loaded from a zip file by its path
    /// keeps that file open for reading, so saving over it fails until the enumeration ends.
    /// </para>
    /// </remarks>
    /// <param name="timeLogs">TimeLogs of tasks in <see cref="TaskData"/>, e.g. <c>task.TimeLogs</c>; they are taken when this is called.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One result per TimeLog, in the order given.</returns>
    /// <exception cref="ArgumentException">A TimeLog is <see langword="null"/> or not part of the set.</exception>
    /// <exception cref="InvalidOperationException">While enumerating: the set was loaded from a stream that is now closed.</exception>
    public IAsyncEnumerable<TimeLogHeaderResult> ReadTimeLogHeadersAsync(
        IEnumerable<IsoTimeLog> timeLogs, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(timeLogs);
        var list = timeLogs.ToList();
        foreach (var timeLog in list)
        {
            if (timeLog is null)
            {
                throw new ArgumentException("The TimeLogs contain null.", nameof(timeLogs));
            }

            CheckPartOfSet(timeLog, nameof(timeLogs));
        }

        return ReadTimeLogHeadersCoreAsync(list, cancellationToken);
    }

    private async IAsyncEnumerable<TimeLogHeaderResult> ReadTimeLogHeadersCoreAsync(
        List<IsoTimeLog> timeLogs, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var locate = Locator();
        var session = new HeaderReadSession(_source);
        try
        {
            foreach (var timeLog in timeLogs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = timeLog.FileName + ".XML";
                var refused = timeLog.FileName.Length == 0 || !timeLog.HasType
                    ? Diagnostic.Create(
                        IsoXmlDiagnostics.MissingRequiredAttribute, timeLog, locate(timeLog), timeLog.AttributeName(timeLog.FileName.Length == 0 ? "A" : "C"))
                    : timeLog.Type != IsoTimeLogType.Binary
                        ? Diagnostic.Create(
                            IsoXmlDiagnostics.TimeLogHeaderNotRead,
                            timeLog,
                            locate(timeLog),
                            name,
                            string.Format(CultureInfo.InvariantCulture, "the TimeLog has the type {0}; the standard defines only type 1 (binary)", (byte)timeLog.Type))
                        : FindReferencedFile(name) is not { } missing
                            ? MissingFileDiagnostic(timeLog, name, locate(timeLog))
                            : !missing.IsAvailable ? UnavailableFileDiagnostic(missing) : null;
                if (refused is not null)
                {
                    yield return new TimeLogHeaderResult(timeLog, null, [refused]);
                    continue;
                }

                var file = FindReferencedFile(name)!;

                var (header, diagnostics) = await TryReadTimeLogHeaderAsync(file, session, cancellationToken).ConfigureAwait(false);
                yield return new TimeLogHeaderResult(timeLog, header, diagnostics.AsReadOnly());
            }
        }
        finally
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Starts writing a new TimeLog for a task of the set, e.g.
    /// <c>await using var log = set.CreateTimeLog(task, header); await log.WriteAsync(entry); await log.CommitAsync();</c>.
    /// Nothing changes in the set until <see cref="PendingTimeLog.CommitAsync"/>.
    /// </summary>
    /// <param name="task">A task in <see cref="TaskData"/>.</param>
    /// <param name="header">The header, which states what each record holds; one header can serve several TimeLogs.</param>
    /// <returns>The TimeLog being written, kept in memory until it is committed.</returns>
    /// <exception cref="ArgumentException">
    /// The task is not part of the set, or the header was read from a file and breaks the schema (see
    /// <see cref="TimeLogWriter(Stream, TimeLogHeader, bool)"/>).
    /// </exception>
    public PendingTimeLog CreateTimeLog(IsoTask task, TimeLogHeader header)
    {
        Guard.NotNull(task);
        Guard.NotNull(header);
        CheckTaskOfSet(task, nameof(task));
        header.ThrowIfNotWritable(nameof(header));
        return new PendingTimeLog(this, task, header);
    }

    /// <summary>Adds a written TimeLog to a task: its TLG element, with the next free name, and its two files.</summary>
    internal IsoTimeLog AddTimeLog(IsoTask task, TimeLogHeader header, ArraySegment<byte> binary)
    {
        if (!task.IsDescendantOf(TaskData))
        {
            throw new InvalidOperationException("The task is no longer part of the set.");
        }

        var name = FreeTimeLogName();
        var timeLog = new IsoTimeLog { FileName = name, FileLength = checked((uint)binary.Count), Type = IsoTimeLogType.Binary };
        var headerContent = new ArraySegment<byte>(header.ToXml());
        SetFileContent(name + ".XML", f => f.Replace(headerContent));
        SetFileContent(name + ".BIN", f => f.Replace(binary));
        task.TimeLogs.Add(timeLog);
        return timeLog;
    }

    private void CheckTaskOfSet(IsoTask task, string paramName)
    {
        if (!task.IsDescendantOf(TaskData))
        {
            throw new ArgumentException("The task is not part of the set's task data.", paramName);
        }
    }

    /// <summary>The name for a new TimeLog (the schema's pattern is TLG and five digits).</summary>
    private string FreeTimeLogName() =>
        FreeNumberedName("TLG", ReferencingElements<IsoTimeLog>().Select(t => t.FileName), ".XML", ".BIN");

    /// <summary>
    /// A name of the prefix and five digits for new files with the given extensions: one above the highest number that an
    /// element (<paramref name="names"/>) or a file of the set (with any extension) uses, so names sort in creation
    /// order; once 99999 is taken, the lowest free number.
    /// </summary>
    private string FreeNumberedName(string prefix, IEnumerable<string> names, params string[] extensions)
    {
        var used = new HashSet<int>(
            names.Concat(SetFiles.Select(f => Path.GetFileNameWithoutExtension(f.RelativePath)))
                .Select(n => NumberOf(prefix, n))
                .Where(n => n > 0));
        var next = used.Count == 0 ? 1 : used.Max() + 1;
        var candidates = Enumerable.Range(next, Math.Max(0, 100_000 - next)).Concat(Enumerable.Range(1, 99_999));
        foreach (var number in candidates)
        {
            var name = prefix + number.ToString("D5", CultureInfo.InvariantCulture);
            if (!used.Contains(number) && extensions.All(e => IsFreeFileName(name + e)))
            {
                return name;
            }
        }

        throw new InvalidOperationException($"Every name from {prefix}00001 to {prefix}99999 is taken.");
    }

    /// <summary>The number of a name of the prefix and five digits (ignoring case), or 0 for any other name.</summary>
    private static int NumberOf(string prefix, string name) =>
        name.Length == prefix.Length + 5 && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.Skip(prefix.Length).All(c => c is >= '0' and <= '9')
            ? name.Skip(prefix.Length).Aggregate(0, (number, digit) => (number * 10) + (digit - '0'))
            : 0;

    private bool IsFreeFileName(string name) => FindFile(name) is null && FileNameProblem(name) is null;

    /// <summary>
    /// Reads and parses a TimeLog header, as <see cref="OpenTimeLogAsync"/> and validation do; throws if the layout of
    /// the records cannot be known from it. <paramref name="subject"/> names the header in the exception's message, if
    /// not as "The TimeLog header '…'".
    /// </summary>
    private async Task<(TimeLogHeader Header, List<Diagnostic> Diagnostics)> ReadTimeLogHeaderAsync(
        SetFile headerFile, IReadSession? session, string? subject, CancellationToken cancellationToken)
    {
        ArraySegment<byte> content;
        var stream = await OpenContentAsync(headerFile, session, budget: null, cancellationToken).ConfigureAwait(false);
        try
        {
            content = await ReadIntoMemoryAsync(headerFile.RelativePath, stream, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }

        return TimeLogHeaderParser.Parse(content, TaskDataFolder + headerFile.RelativePath, subject);
    }

    /// <summary>Whether the records of a binary file hold every position field (see <see cref="TimeLogFormat.StartsWithEveryField"/>).</summary>
    private async Task<bool> StartsWithEveryFieldAsync(SetFile binary, TimeLogHeader header, CancellationToken cancellationToken)
    {
        var start = new byte[TimeLogFormat.MaxRecordSize + TimeLogFormat.TimeSize];
        var length = 0;
        var stream = await OpenContentAsync(binary, session: null, budget: null, cancellationToken).ConfigureAwait(false);
        try
        {
            int read;
            while (length < start.Length
                && (read = await stream.ReadChunkAsync(start, length, start.Length - length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                length += read;
            }
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }

        return TimeLogFormat.StartsWithEveryField(new ArraySegment<byte>(start, 0, length), header.ValueDefinitions.Count);
    }

    /// <summary>
    /// Reads the header of each binary TimeLog for validation and reports what <see cref="OpenTimeLogAsync"/> would find
    /// in it, and a header that cannot be read or does not describe the records
    /// (<see cref="IsoXmlDiagnostics.TimeLogHeaderNotRead"/>). A header the set lacks or cannot use is left to the
    /// diagnostics about the set's files.
    /// </summary>
    private async Task ReportTimeLogHeadersAsync(List<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var read = new HashSet<SetFile>();
        var session = new HeaderReadSession(_source);
        try
        {
            foreach (var timeLog in ReferencingElements<IsoTimeLog>().Where(t => t.Type == IsoTimeLogType.Binary))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (FindReferencedFile(timeLog.FileName + ".XML") is not { IsAvailable: true } file || !read.Add(file))
                {
                    continue;
                }

                var (_, found) = await TryReadTimeLogHeaderAsync(file, session, cancellationToken).ConfigureAwait(false);
                diagnostics.AddRange(found);
            }
        }
        finally
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads a TimeLog header as validation reports it: the header and the problems in it, or no header and
    /// <see cref="IsoXmlDiagnostics.TimeLogHeaderNotRead"/>, also when the source cannot be opened.
    /// </summary>
    private async Task<(TimeLogHeader? Header, List<Diagnostic> Diagnostics)> TryReadTimeLogHeaderAsync(
        SetFile file, HeaderReadSession session, CancellationToken cancellationToken)
    {
        try
        {
            var reader = await session.ForAsync(file, cancellationToken).ConfigureAwait(false);

            // The diagnostic names the file; the reason calls it "the file", as for other XML files.
            return await ReadTimeLogHeaderAsync(file, reader, "The file", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or IsoXmlLimitExceededException or IsoXmlFormatException)
        {
            return (null, [Diagnostic.Create(
                IsoXmlDiagnostics.TimeLogHeaderNotRead,
                (e as IsoXmlFormatException)?.Location ?? FileLocation(file.RelativePath),
                file.RelativePath,
                e.Message.TrimEnd('.'))]);
        }
    }

    private SetFile TimeLogFile(string name)
    {
        var file = FindReferencedFile(name)
            ?? throw new IsoXmlFormatException($"The set does not contain the TimeLog file '{name}'.", FileLocation(name));
        return file.IsAvailable
            ? file
            : throw new IsoXmlFormatException($"The TimeLog file '{file.RelativePath}' cannot be read: {file.UnavailableReason}", FileLocation(file.RelativePath));
    }

    /// <summary>
    /// One read session for many TimeLog headers, started with the first header the source holds. A session that cannot
    /// be started is tried again with the next header, so each header gets its own diagnostic.
    /// </summary>
    private sealed class HeaderReadSession(ITaskDataSource? source) : IAsyncDisposable
    {
        private IReadSession? _session;

        /// <summary>The session to read a file with; <see langword="null"/> for a file the set holds in memory.</summary>
        public async ValueTask<IReadSession?> ForAsync(SetFile file, CancellationToken cancellationToken) =>
            file.IsChanged ? null : _session ??= await Batch.BeginAsync(source!, cancellationToken).ConfigureAwait(false);

        public ValueTask DisposeAsync() => _session?.DisposeAsync() ?? default;
    }
}
