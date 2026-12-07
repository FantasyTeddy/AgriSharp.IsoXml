using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
#if !NET
using AgriSharp.IsoXml.Internal;
#endif

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// A TimeLog opened with <see cref="TaskDataSet.OpenTimeLogAsync"/>: its header, and one pass over the records of its
/// binary file. Enumerate it once, either directly for the records or through <see cref="ReadStatesAsync"/>; to read the records
/// again, open the TimeLog again.
/// </summary>
/// <remarks>
/// <para>
/// Records are read one at a time, so memory use does not grow with the file. Damaged data does not throw: the record
/// after it carries an <see cref="TimeLogRecord.Issue"/>, and data at the end that holds no readable record is counted
/// in <see cref="UnreadBytes"/>. The standard does not say how to read damaged data; the reader does it as isoxml-go
/// does, which states that it reproduces IO-Tool.
/// </para>
/// <para>
/// <see cref="IsoXmlResult.Diagnostics"/> lists the problems found in the header when the TimeLog is opened. When the
/// enumeration ends or stops, or the reader is disposed, it is replaced by a list that also sums up the problems found
/// in the records read, one diagnostic per kind; a list obtained earlier does not change.
/// </para>
/// <para>
/// The binary file is opened when the enumeration starts and closed when it ends or the reader is disposed. Reading it
/// can still fail: the enumeration then throws, e.g. an <see cref="IOException"/>, an
/// <see cref="UnauthorizedAccessException"/>, an <see cref="IsoXmlFormatException"/> if the set no longer holds the file
/// or it is shorter or longer than the length its source listed when the set was loaded, or an <see cref="InvalidOperationException"/> if the set was loaded from a stream
/// that is now closed. A reader is not safe for use from several threads at once.
/// </para>
/// </remarks>
public sealed class TimeLogReader : IsoXmlResult, IAsyncEnumerable<TimeLogRecord>, IAsyncDisposable
{
    private readonly TimeLogHeader _header;
    private readonly string _path;
    private readonly Func<CancellationToken, Task<Stream>> _openBinary;
    private readonly Tally _skipped = new();
    private readonly Tally _sameTime = new();
    private readonly Tally _earlierTime = new();
    private readonly Tally _invalidValueIndex = new();
    private long _skippedBytes;
    private long? _truncatedAt;
    private Stream? _stream;
    private bool _started;
    private bool _summarized;
    private bool _disposed;

    internal TimeLogReader(
        string name,
        TimeLogHeader header,
        IReadOnlyList<Diagnostic> diagnostics,
        string path,
        long? length,
        Func<CancellationToken, Task<Stream>> openBinary)
        : base(diagnostics)
    {
        Name = name;
        Length = length;
        _header = header;
        _path = path;
        _openBinary = openBinary;
    }

    /// <summary>The name of the TimeLog's files without extension, e.g. <c>TLG00001</c>.</summary>
    public string Name { get; }

    /// <summary>
    /// The size of the binary file (<c>TLGnnnnn.BIN</c>) in bytes when the TimeLog was opened, or <see langword="null"/> if
    /// its storage does not state it. With a record's <see cref="TimeLogRecord.ByteOffset"/>, it tells how far reading
    /// has come, e.g. for a progress bar. A file in a folder that is still being written can grow after it.
    /// </summary>
    public long? Length { get; }

    /// <summary>The header: which position fields and values the records hold.</summary>
    public TimeLogHeader Header => _header;

    /// <summary>Whether the reader has read to the end of the file.</summary>
    public bool IsAtEnd { get; private set; }

    /// <summary>
    /// The number of bytes at the end of the file that held no readable record, because they did not start with a
    /// plausible time (see <see cref="TimeLogIssue.SkippedBytes"/>) or are too few for one. It is 0 for an undamaged
    /// file, and 0 until <see cref="IsAtEnd"/>.
    /// </summary>
    public long UnreadBytes { get; private set; }

    /// <summary>
    /// Throws an <see cref="IsoXmlDiagnosticsException"/> if <see cref="IsoXmlResult.Diagnostics"/> has errors, e.g. a
    /// value definition in the header without a valid DDI; otherwise returns this reader. Call it before reading to
    /// refuse such a header.
    /// </summary>
    [SuppressMessage("Usage", "VSTHRD200", Justification = "Checks the diagnostics and returns this reader; nothing is awaited here.")]
    public TimeLogReader ThrowIfErrors()
    {
        ThrowIfErrorsCore("Opening the TimeLog '" + Name + "'");
        return this;
    }

    /// <summary>Reads the records.</summary>
    /// <exception cref="InvalidOperationException">The reader was already enumerated.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The reader was disposed; also thrown by the enumeration if the reader is disposed while it runs.
    /// </exception>
    public IAsyncEnumerator<TimeLogRecord> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        Start();
        return ReadAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
    }

    /// <summary>
    /// Reads the records as states: each record with the last known position and the last known value for each of the
    /// header's value definitions, as most records hold only the values that changed. The reader is enumerated once, either
    /// directly or through this; calling this counts as that one enumeration.
    /// </summary>
    /// <exception cref="InvalidOperationException">The reader was already enumerated.</exception>
    /// <exception cref="ObjectDisposedException">The reader was disposed.</exception>
    /// <param name="cancellationToken">The cancellation token.</param>
    public IAsyncEnumerable<TimeLogState> ReadStatesAsync(CancellationToken cancellationToken = default)
    {
        Start();
        return new Once<TimeLogState>(EnumerateStatesAsync(cancellationToken));
    }

    /// <inheritdoc/>
    public override string ToString() => Name;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        if (_started)
        {
            Summarize();
        }

        await DisposeStreamAsync().ConfigureAwait(false);
    }

    private void Start()
    {
        ThrowIfDisposed();
        if (_started)
        {
            throw new InvalidOperationException("The TimeLog reader was already read; open the TimeLog again to read it again.");
        }

        _started = true;
    }

    private void ThrowIfDisposed()
    {
#if NET
        ObjectDisposedException.ThrowIf(_disposed, this);
#else
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TimeLogReader));
        }
#endif
    }

    private async IAsyncEnumerable<TimeLogRecord> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        _stream = await _openBinary(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            // The decoder decodes what is buffered without awaiting; the file is read about every 64 KiB.
            var decoder = new TimeLogDecoder(_stream, _header);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                while (decoder.TryDecode(out var record))
                {
                    Count(record);
                    yield return record;
                    ThrowIfDisposed();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (decoder.IsDone)
                {
                    break;
                }

                await decoder.FillAsync(cancellationToken).ConfigureAwait(false);
            }

            UnreadBytes = decoder.UnreadBytes;
            IsAtEnd = true;
        }
        finally
        {
            Summarize();
            await DisposeStreamAsync().ConfigureAwait(false);
        }
    }

    private async IAsyncEnumerable<TimeLogState> EnumerateStatesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var count = _header.ValueDefinitions.Count;
        var values = new int[count];
        var known = new bool[count];
        GeoPosition? position = null;
        await foreach (var record in ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            // A state shares its arrays with the previous one until a value changes, or a value is known for the first time.
            if (record.Values.Count > 0)
            {
                values = (int[])values.Clone();
                foreach (var value in record.Values)
                {
                    var index = value.Definition.Index;
                    values[index] = value.Value;
                    if (!known[index])
                    {
                        known = (bool[])known.Clone();
                        known[index] = true;
                    }
                }
            }

            position = record.Position ?? position;
            yield return new TimeLogState(_header, record, position, values, known);
        }
    }

    private void Count(TimeLogRecord record)
    {
        var issue = record.Issue;
        if (issue == TimeLogIssue.None)
        {
            return;
        }

        if ((issue & TimeLogIssue.SkippedBytes) != 0)
        {
            _skipped.Add(record.ByteOffset);
            _skippedBytes += record.SkippedBytes;
        }

        if ((issue & TimeLogIssue.SameTime) != 0)
        {
            _sameTime.Add(record.ByteOffset);
        }

        if ((issue & TimeLogIssue.EarlierTime) != 0)
        {
            _earlierTime.Add(record.ByteOffset);
        }

        if ((issue & TimeLogIssue.InvalidValueIndex) != 0)
        {
            _invalidValueIndex.Add(record.ByteOffset);
        }

        if ((issue & TimeLogIssue.Truncated) != 0)
        {
            _truncatedAt = record.ByteOffset;
        }
    }

    private void Summarize()
    {
        if (_summarized)
        {
            return;
        }

        _summarized = true;
        var location = new DiagnosticLocation(_path);
        var diagnostics = new List<Diagnostic>(Diagnostics);
        if (_skipped.Count > 0)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.TimeLogBytesSkipped, location, _path, _skipped.Count, _skippedBytes, _skipped.First));
        }

        if (_sameTime.Count > 0)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.TimeLogSameTime, location, _path, _sameTime.Count, _sameTime.First));
        }

        if (_earlierTime.Count > 0)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.TimeLogEarlierTime, location, _path, _earlierTime.Count, _earlierTime.First));
        }

        if (_invalidValueIndex.Count > 0)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.TimeLogInvalidValueIndex, location, _path, _invalidValueIndex.Count, _invalidValueIndex.First));
        }

        if (_truncatedAt is { } truncatedAt)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.TimeLogTruncated, location, _path, truncatedAt));
        }

        if (UnreadBytes > 0)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.TimeLogUnreadBytes, location, _path, UnreadBytes));
        }

        if (diagnostics.Count > Diagnostics.Count)
        {
            ReplaceDiagnostics(diagnostics.AsReadOnly());
        }
    }

    private async ValueTask DisposeStreamAsync()
    {
        if (_stream is { } stream)
        {
            _stream = null;
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>An enumerable that can be enumerated once.</summary>
    private sealed class Once<T>(IAsyncEnumerable<T> inner) : IAsyncEnumerable<T>
    {
        private bool _used;

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            if (_used)
            {
                throw new InvalidOperationException("The TimeLog reader was already read; open the TimeLog again to read it again.");
            }

            _used = true;
            return inner.GetAsyncEnumerator(cancellationToken);
        }
    }

    /// <summary>How many records had one kind of problem, and where the first one is.</summary>
    private sealed class Tally
    {
        public long Count { get; private set; }

        public long First { get; private set; }

        public void Add(long byteOffset)
        {
            if (Count++ == 0)
            {
                First = byteOffset;
            }
        }
    }
}
