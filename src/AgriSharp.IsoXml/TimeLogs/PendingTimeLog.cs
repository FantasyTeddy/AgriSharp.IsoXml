using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// A TimeLog being written for a task of a <see cref="TaskDataSet"/>, created with
/// <see cref="TaskDataSet.CreateTimeLog"/>. The records are kept in memory; <see cref="CommitAsync"/> adds the TimeLog to
/// the task and its files to the set, and disposing without committing discards it, leaving the set unchanged.
/// </summary>
/// <remarks>
/// For logs that should reach a file as they are written, e.g. on a task controller, use <see cref="TimeLogWriter"/>
/// on a file stream. In memory, a TimeLog can hold at most 2 GB of records. A pending TimeLog is not safe for use from
/// several threads at once.
/// </remarks>
public sealed class PendingTimeLog : IAsyncDisposable
{
    private const string LimitName = "2 GB, the most that fits in memory";

    private readonly TaskDataSet _set;
    private readonly IsoTask _task;
    private readonly MemoryStream _binary = new();
    private readonly TimeLogWriter _writer;
    private bool _done;

    internal PendingTimeLog(TaskDataSet set, IsoTask task, TimeLogHeader header)
    {
        _set = set;
        _task = task;
        // The memory stream is the buffer; the writer's own needs to hold one record only.
        _writer = new TimeLogWriter(_binary, header, leaveOpen: true, bufferSize: 0);
    }

    /// <summary>
    /// The most bytes of records the TimeLog holds: those of the largest byte array; tests set less.
    /// </summary>
    internal long MaxBytes { get; set; } = CountingReadStream.MaxArrayLength;

    /// <summary>The header of the TimeLog.</summary>
    public TimeLogHeader Header => _writer.Header;

    /// <summary>The length of the records written so far, in bytes.</summary>
    public long BytesWritten => _writer.BytesWritten;

    /// <summary>Writes a record, as <see cref="TimeLogWriter.WriteAsync"/> does.</summary>
    /// <param name="entry">The record; the entry can be reused.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentException">The entry cannot be stored as it is (see <see cref="TimeLogWriter.WriteAsync"/>); nothing is written.</exception>
    /// <exception cref="InvalidOperationException">The TimeLog was committed or discarded.</exception>
    /// <exception cref="IsoXmlLimitExceededException">
    /// The records could pass 2 GB, the most a TimeLog in memory holds; nothing is written, and the records written so
    /// far can still be committed.
    /// </exception>
    public ValueTask WriteAsync(TimeLogEntry entry, CancellationToken cancellationToken = default)
    {
        ThrowIfDone();
        // Refused before the memory stream would fail, which would leave the TimeLog unusable.
        if (_writer.BytesWritten + TimeLogFormat.MaxRecordSize > MaxBytes)
        {
            throw new IsoXmlLimitExceededException(
                "The TimeLog's records would pass 2 GB, the most a TimeLog in memory holds; "
                + "commit it, and write further records into a new one.",
                LimitName,
                MaxBytes);
        }

        return _writer.WriteAsync(entry, cancellationToken);
    }

    /// <summary>
    /// Adds the TimeLog to the set: a <c>TLG</c> element in the task's <see cref="IsoTask.TimeLogs"/> with its file
    /// length and type 1 (binary), and the header <c>TLGnnnnn.XML</c> and binary file <c>TLGnnnnn.BIN</c> in
    /// <see cref="TaskDataSet.Files"/>. The name follows the schema's pattern <c>TLG</c> and five digits; its number is one
    /// above the highest that a TimeLog of any task or a file of the set uses, so names sort in creation order, or the
    /// lowest free one once <c>TLG99999</c> is taken.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The added <c>TLG</c> element.</returns>
    /// <exception cref="InvalidOperationException">
    /// The TimeLog was committed or discarded; the task is no longer part of the set; or every name from
    /// <c>TLG00001</c> to <c>TLG99999</c> is taken.
    /// </exception>
    public async Task<IsoTimeLog> CommitAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDone();
        cancellationToken.ThrowIfCancellationRequested();

        // The records go to memory, so the flush is not cancelled: a cancelled write would leave the writer unusable.
        await _writer.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        // The stream's buffer grows by doubling; keep a copy of exactly the content if much of it is unused.
        var length = (int)_binary.Length;
        var content = _binary.Capacity - length > length / 8
            ? new ArraySegment<byte>(_binary.ToArray())
            : new ArraySegment<byte>(_binary.GetBuffer(), 0, length);
        var timeLog = _set.AddTimeLog(_task, Header, content);
        _done = true;
        await _writer.DisposeAsync().ConfigureAwait(false);
        return timeLog;
    }

    /// <summary>Discards the TimeLog unless it was committed.</summary>
    public async ValueTask DisposeAsync()
    {
        if (!_done)
        {
            _done = true;
            await _writer.DisposeAsync().ConfigureAwait(false);
            _binary.SetLength(0);
            _binary.Capacity = 0;
        }
    }

    private void ThrowIfDone()
    {
        if (_done)
        {
            throw new InvalidOperationException("The TimeLog was already committed or discarded.");
        }
    }
}
