using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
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
    /// <exception cref="ArgumentException">The TimeLog is not part of the set, or has no file name.</exception>
    /// <exception cref="IsoXmlFormatException">
    /// The TimeLog type is not 1 (binary), the only one the standard defines; the set lacks the header or the binary
    /// file, or one is not available; or the header does not describe the records: it is not XML, its root is not TIM,
    /// or it logs a position field the standard does not define.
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
            throw new ArgumentException("The TimeLog has no file name.", nameof(timeLog));
        }

        if (timeLog.Type != IsoTimeLogType.Binary)
        {
            throw new IsoXmlFormatException(
                $"The TimeLog '{timeLog.FileName}' has the type {(byte)timeLog.Type}; the standard defines only type 1 (binary).");
        }

        var headerFile = TimeLogFile(timeLog.FileName + ".XML");
        var binaryName = timeLog.FileName + ".BIN";
        var binaryPath = TimeLogFile(binaryName).RelativePath;
        ArraySegment<byte> content;
        var stream = await OpenContentAsync(headerFile, session: null, budget: null, cancellationToken).ConfigureAwait(false);
        try
        {
            content = await ReadIntoMemoryAsync(headerFile.RelativePath, stream, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }

        var (header, diagnostics) = TimeLogHeaderParser.Parse(content, headerFile.RelativePath);
        return new TimeLogReader(
            timeLog.FileName,
            header,
            diagnostics.AsReadOnly(),
            binaryPath,
            token => OpenContentAsync(TimeLogFile(binaryName), session: null, budget: null, token));
    }

    private SetFile TimeLogFile(string name)
    {
        var file = FindReferencedFile(name)
            ?? throw new IsoXmlFormatException($"The set does not contain the TimeLog file '{name}'.", new DiagnosticLocation(name));
        return file.IsAvailable
            ? file
            : throw new IsoXmlFormatException($"The TimeLog file '{file.RelativePath}' cannot be read: {file.UnavailableReason}", new DiagnosticLocation(file.RelativePath));
    }
}
