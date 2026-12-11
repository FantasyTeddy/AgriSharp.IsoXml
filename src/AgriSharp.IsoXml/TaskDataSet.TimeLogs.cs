using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
    /// <exception cref="ArgumentException">The TimeLog is not part of the set.</exception>
    /// <exception cref="IsoXmlFormatException">
    /// The TimeLog has no file name; its type is not 1 (binary), the only one the standard defines; the set lacks the
    /// header or the binary file, or one is not available; or the header does not describe the records: it is not XML,
    /// its root is not TIM, or it logs a position field the standard does not define.
    /// </exception>
    /// <exception cref="IsoXmlLimitExceededException">The header is larger than <see cref="LoadOptions.MaxSetSize"/>.</exception>
    /// <exception cref="IOException">The header cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The header cannot be read, as access to it is denied.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    public async Task<TimeLogReader> OpenTimeLogAsync(IsoTimeLog timeLog, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(timeLog);
        if (!ReferenceEquals(TopLevelOf(timeLog, nameof(timeLog)).Parent, TaskData))
        {
            throw new ArgumentException("The TimeLog is not part of the set's task data.", nameof(timeLog));
        }

        if (timeLog.FileName.Length == 0)
        {
            throw new IsoXmlFormatException("The TimeLog has no file name.", Locator()(timeLog));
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
        return new TimeLogReader(
            timeLog.FileName,
            header,
            diagnostics.AsReadOnly(),
            binaryPath,
            binaryLength,
            token => OpenContentAsync(TimeLogFile(binaryName), session: null, budget: null, token));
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
        if (!ReferenceEquals(task.Parent, TaskData))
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
        if (!ReferenceEquals(task.Parent, TaskData))
        {
            throw new ArgumentException("The task is not part of the set's task data.", paramName);
        }
    }

    /// <summary>The name for a new TimeLog (the schema's pattern is TLG and five digits).</summary>
    private string FreeTimeLogName() =>
        FreeNumberedName("TLG", TaskData.Tasks.SelectMany(t => t.TimeLogs).Select(t => t.FileName), ".XML", ".BIN");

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

    /// <summary>
    /// Reads the header of each binary TimeLog for validation and reports what <see cref="OpenTimeLogAsync"/> would find
    /// in it, and a header that cannot be read or does not describe the records
    /// (<see cref="IsoXmlDiagnostics.TimeLogHeaderNotRead"/>). A header the set lacks or cannot use is left to the
    /// diagnostics about the set's files.
    /// </summary>
    private async Task ReportTimeLogHeadersAsync(List<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var read = new HashSet<SetFile>();
        IReadSession? session = null;
        try
        {
            foreach (var timeLog in TaskData.Tasks.SelectMany(t => t.TimeLogs).Where(t => t.FileName.Length > 0 && t.Type == IsoTimeLogType.Binary))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (FindReferencedFile(timeLog.FileName + ".XML") is not { IsAvailable: true } file || !read.Add(file))
                {
                    continue;
                }

                try
                {
                    if (!file.IsChanged)
                    {
                        session ??= await Batch.BeginAsync(_source!, cancellationToken).ConfigureAwait(false);
                    }

                    // The diagnostic names the file; the reason calls it "the file", as for other XML files.
                    var (_, found) = await ReadTimeLogHeaderAsync(file, session, "The file", cancellationToken).ConfigureAwait(false);
                    diagnostics.AddRange(found);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or IsoXmlLimitExceededException or IsoXmlFormatException)
                {
                    diagnostics.Add(Diagnostic.Create(
                        IsoXmlDiagnostics.TimeLogHeaderNotRead,
                        (e as IsoXmlFormatException)?.Location ?? FileLocation(file.RelativePath),
                        file.RelativePath,
                        e.Message.TrimEnd('.')));
                }
            }
        }
        finally
        {
            if (session is not null)
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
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
}
