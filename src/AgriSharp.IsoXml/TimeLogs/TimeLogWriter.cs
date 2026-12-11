using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// Writes the records of a TimeLog's binary file (<c>TLGnnnnn.BIN</c>) to a stream, one at a time, so memory use does
/// not grow with the file. Write the header to <c>TLGnnnnn.XML</c> with <see cref="TimeLogHeader.WriteXmlAsync"/>, and
/// reference both from a <c>TLG</c> element of the task. To add a TimeLog to a <see cref="TaskDataSet"/>, use
/// <see cref="TaskDataSet.CreateTimeLog"/> instead.
/// </summary>
/// <remarks>
/// <para>
/// Records are buffered; <see cref="FlushAsync"/> writes them to the stream and flushes it, e.g. regularly so that a
/// power loss loses little. Disposing flushes too. A writer is not safe for use from several threads at once.
/// </para>
/// <para>
/// Each record is written as given, except a time that readers would not accept after the previous record's. The
/// standard sets no rule for the order of the times, but readers that follow isoxml-go, as <see cref="TimeLogReader"/>
/// does, skip a record whose time is more than an hour earlier than the previous one, on an earlier day or more than
/// three days later as damaged data (see <see cref="TimeLogIssue.SkippedBytes"/>); the writer refuses such a record, so
/// that what it writes can be read back. Start a new TimeLog after a pause of more than three days, or when the clock was
/// set back by more than an hour or to an earlier day. Only the records this writer wrote count as previous ones.
/// </para>
/// <para>
/// A header read from a file can be used too, if it follows the schema, but only its first 256 value definitions can
/// be logged.
/// </para>
/// </remarks>
public sealed class TimeLogWriter : IAsyncDisposable
{
    // The time, every position field, the count and the most values a header can define.
    private const int MaxRecordSize = TimeLogFormat.TimeSize + 24 + 1 + (TimeLogHeader.MaxValueDefinitions * TimeLogFormat.PairSize);

    private const int DefaultBufferSize = 64 * 1024;

    private readonly Stream _stream;
    private readonly bool _leaveOpen;
    private readonly byte[] _buffer;
    private byte[]? _scratch;
    private int _length;
    private bool _hasLast;
    private int _lastMilliseconds;
    private int _lastDays;
    private bool _faulted;
    private bool _disposed;

    /// <summary>Creates a writer that writes records to <paramref name="stream"/>.</summary>
    /// <param name="stream">The stream for the binary file, positioned where the records start, usually an empty file.</param>
    /// <param name="header">The header of the TimeLog, which states what each record holds.</param>
    /// <param name="leaveOpen">Whether to leave the stream open when the writer is disposed.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="stream"/> cannot be written to, or <paramref name="header"/> was read from a file and breaks the
    /// schema, e.g. a value definition without a valid DDI or a position without the latitude, longitude or status.
    /// </exception>
    public TimeLogWriter(Stream stream, TimeLogHeader header, bool leaveOpen = false)
        : this(stream, header, leaveOpen, DefaultBufferSize)
    {
    }

    /// <summary>A writer with a buffer of <paramref name="bufferSize"/> bytes, at least one record.</summary>
    internal TimeLogWriter(Stream stream, TimeLogHeader header, bool leaveOpen, int bufferSize)
    {
        Guard.NotNull(stream);
        Guard.NotNull(header);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written to.", nameof(stream));
        }

        header.ThrowIfNotWritable(nameof(header));

        _stream = stream;
        Header = header;
        _leaveOpen = leaveOpen;
        _buffer = new byte[Math.Max(bufferSize, MaxRecordSize)];
    }

    /// <summary>The header of the TimeLog.</summary>
    public TimeLogHeader Header { get; }

    /// <summary>
    /// The length of the records written so far, in bytes, including those still buffered: the length of the binary
    /// file once it is flushed, e.g. for the <c>TLG</c> element's <c>Filelength</c>, which holds at most 4294967295.
    /// </summary>
    public long BytesWritten { get; private set; }

    /// <summary>
    /// Writes a record. If the entry cannot be stored, this throws before anything is written, and the writer can go
    /// on. The entry is read before this returns, so it can be changed for the next record right away; it is not
    /// changed, so clear <see cref="TimeLogEntry.Values"/> before adding the next record's values.
    /// </summary>
    /// <param name="entry">The record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentException">
    /// The entry cannot be stored as it is: its time does not have <see cref="DateTimeKind.Unspecified"/> or is outside
    /// the file's range; it lacks a position field the header logs, or one is outside the field's range; its GPS time
    /// does not have <see cref="DateTimeKind.Utc"/>; it has more than 255 values, or a value of a definition that is not
    /// part of the header or that a record cannot refer to (a header read from a file can define more than 256); or its
    /// time cannot follow the previous record's: it is on an earlier day, more than an hour earlier on the same day, or
    /// more than three days later.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The writer was disposed.</exception>
    /// <exception cref="InvalidOperationException">An earlier write to the stream failed (see <see cref="FlushAsync"/>).</exception>
    public ValueTask WriteAsync(TimeLogEntry entry, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(entry);
        ThrowIfUnusable();
        cancellationToken.ThrowIfCancellationRequested();
        if (_buffer.Length - _length >= MaxRecordSize)
        {
            var end = Encode(entry, _buffer, _length);
            BytesWritten += end - _length;
            _length = end;
            Remember(entry.Time);
            return default;
        }

        // The buffer is full: encode into scratch space, which checks the entry before anything is written.
        _scratch ??= new byte[MaxRecordSize];
        var size = Encode(entry, _scratch, 0);
        Remember(entry.Time);
        return FlushThenAppendAsync(size, cancellationToken);
    }

    /// <summary>
    /// Writes the buffered records to the stream and flushes it. If writing to the stream fails or is cancelled, the
    /// stream may hold part of the buffered records, so the writer refuses further writes: they could not continue the
    /// file correctly.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ObjectDisposedException">The writer was disposed.</exception>
    /// <exception cref="InvalidOperationException">An earlier write to the stream failed.</exception>
    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfUnusable();
        await WriteBufferAsync(cancellationToken).ConfigureAwait(false);
        await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Flushes the buffered records and, unless the writer was created to leave it open, closes the stream.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (!_faulted)
            {
                await WriteBufferAsync(CancellationToken.None).ConfigureAwait(false);
                await _stream.FlushAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            if (!_leaveOpen)
            {
                await _stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async ValueTask FlushThenAppendAsync(int size, CancellationToken cancellationToken)
    {
        await WriteBufferAsync(cancellationToken).ConfigureAwait(false);
        System.Buffer.BlockCopy(_scratch!, 0, _buffer, 0, size);
        _length = size;
        BytesWritten += size;
    }

    private async ValueTask WriteBufferAsync(CancellationToken cancellationToken)
    {
        if (_length > 0)
        {
            try
            {
                await _stream.WriteChunkAsync(_buffer, 0, _length, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Part of the buffer may have reached the stream; writing it again would duplicate records.
                _faulted = true;
                throw;
            }

            _length = 0;
        }
    }

    /// <summary>Remembers the time of the record just written, as the reader compares the next one with it.</summary>
    private void Remember(DateTime time)
    {
        _hasLast = true;
        _lastMilliseconds = (int)TimeLogFormat.Milliseconds(time.TimeOfDay);
        _lastDays = (int)TimeLogFormat.DaysOf(time);
    }

    /// <summary>Encodes a record at <paramref name="start"/>; returns where it ends. Throws before anything counts if the entry cannot be stored.</summary>
    private int Encode(TimeLogEntry entry, byte[] buffer, int start)
    {
        var time = entry.Time;
        if (time.Kind != DateTimeKind.Unspecified)
        {
            throw Invalid($"The time has the kind {time.Kind}; give the time of the task controller's clock, with DateTimeKind.Unspecified.");
        }

        var days = TimeLogFormat.DaysOf(time);
        if (days is < 0 or > TimeLogFormat.MaxDays)
        {
            throw Invalid($"The time {Format(time)} is outside the range of a TimeLog, 1980-01-01 to {Format(TimeLogFormat.TimeOf(TimeLogFormat.MaxDays, 0))} (end of day).");
        }

        var milliseconds = (int)TimeLogFormat.Milliseconds(time.TimeOfDay);
        if (_hasLast && !TimeLogFormat.CanFollow(milliseconds, (int)days, _lastMilliseconds, _lastDays))
        {
            throw Invalid(
                $"The time {Format(time)} cannot follow the previous record's {Format(TimeLogFormat.TimeOf(_lastDays, _lastMilliseconds))}: readers "
                + "skip a time on an earlier day, more than an hour earlier on the same day, or more than three days later as damaged data. "
                + "Start a new TimeLog for it.");
        }

        var at = start;
        WriteInt32(buffer, ref at, milliseconds);
        WriteUInt16(buffer, ref at, (ushort)days);

        var logged = Header.LoggedFields;
        if ((logged & (TimeLogPositionFields.North | TimeLogPositionFields.East)) != 0)
        {
            var position = entry.Position ?? throw Invalid("The entry has no position, which the header logs.");
            if ((logged & TimeLogPositionFields.North) != 0)
            {
                WriteInt32(buffer, ref at, Degrees(position.Latitude, 90, "latitude"));
            }

            if ((logged & TimeLogPositionFields.East) != 0)
            {
                WriteInt32(buffer, ref at, Degrees(position.Longitude, 180, "longitude"));
            }
        }

        if ((logged & TimeLogPositionFields.Up) != 0)
        {
            var altitude = entry.Position?.Altitude ?? throw Invalid("The entry has no altitude, which the header logs.");
            WriteInt32(buffer, ref at, TimeLogFormat.IsAltitude(altitude)
                ? (int)altitude
                : throw Invalid(string.Format(CultureInfo.InvariantCulture, "The altitude {0} mm does not fit the file's range, int32 millimetres.", altitude)));
        }

        if ((logged & TimeLogPositionFields.Status) != 0)
        {
            var status = (byte)(entry.PositionStatus ?? throw Invalid("The entry has no position status, which the header logs."));
            buffer[at++] = TimeLogFormat.IsStatus(status) ? status : throw Invalid($"The position status {status} is not one of the schema's values 0 to 15.");
        }

        if ((logged & TimeLogPositionFields.Pdop) != 0)
        {
            WriteUInt16(buffer, ref at, Dop(entry.Pdop, "PDOP"));
        }

        if ((logged & TimeLogPositionFields.Hdop) != 0)
        {
            WriteUInt16(buffer, ref at, Dop(entry.Hdop, "HDOP"));
        }

        if ((logged & TimeLogPositionFields.Satellites) != 0)
        {
            var satellites = entry.Satellites ?? throw Invalid("The entry has no number of satellites, which the header logs.");
            buffer[at++] = TimeLogFormat.IsSatellites(satellites) ? satellites : throw Invalid("The number of satellites 255 is above the schema's maximum of 254.");
        }

        if ((logged & (TimeLogPositionFields.GpsUtcTime | TimeLogPositionFields.GpsUtcDate)) != 0)
        {
            var gps = entry.GpsUtcTime ?? throw Invalid("The entry has no GPS time, which the header logs.");
            if (gps.Kind != DateTimeKind.Utc)
            {
                throw Invalid($"The GPS time has the kind {gps.Kind}; it must have DateTimeKind.Utc.");
            }

            var gpsDays = TimeLogFormat.DaysOf(gps);
            if (!TimeLogFormat.IsGpsDate(gpsDays))
            {
                throw Invalid($"The GPS time {Format(gps)} is outside the schema's range of GPS dates, 1980-01-01 plus 65534 days.");
            }

            if ((logged & TimeLogPositionFields.GpsUtcTime) != 0)
            {
                WriteInt32(buffer, ref at, (int)TimeLogFormat.Milliseconds(gps.TimeOfDay));
            }

            if ((logged & TimeLogPositionFields.GpsUtcDate) != 0)
            {
                WriteUInt16(buffer, ref at, (ushort)gpsDays);
            }
        }

        var values = entry.Values;
        if (values.Count > byte.MaxValue)
        {
            throw Invalid($"The entry has {values.Count} values; a record holds at most 255.");
        }

        buffer[at++] = (byte)values.Count;
        for (var i = 0; i < values.Count; i++)
        {
            var value = values[i];
            if (!ReferenceEquals(value.Definition.Header, Header))
            {
                throw Invalid($"The value definition '{value.Definition}' is not part of the writer's header.");
            }

            if (value.Definition.Index > byte.MaxValue)
            {
                throw Invalid($"The value definition '{value.Definition}' cannot be logged: a record refers to the first 256 definitions only.");
            }

            buffer[at++] = (byte)value.Definition.Index;
            WriteInt32(buffer, ref at, value.Value);
        }

        return at;
    }

    // Degrees are stored in units of 1e-7, rounded half away from zero as isoxml-go does; the standard does not say
    // whether to round or truncate.
    private static int Degrees(double degrees, double limit, string name) =>
        degrees >= -limit && degrees <= limit
            ? (int)Math.Round(degrees * 1e7, MidpointRounding.AwayFromZero)
            : throw Invalid($"The {name} {Format(degrees)} is outside -{Format(limit)} to {Format(limit)}.");

    private static ushort Dop(double? dop, string name)
    {
        var value = dop ?? throw Invalid($"The entry has no {name}, which the header logs.");
        return TimeLogFormat.IsDop(value)
            ? (ushort)Math.Round(value * 10, MidpointRounding.AwayFromZero)
            : throw Invalid($"The {name} {Format(value)} is outside the schema's range, 0 to 99.9.");
    }

    private static void WriteInt32(byte[] buffer, ref int at, int value)
    {
        buffer[at++] = (byte)value;
        buffer[at++] = (byte)(value >> 8);
        buffer[at++] = (byte)(value >> 16);
        buffer[at++] = (byte)(value >> 24);
    }

    private static void WriteUInt16(byte[] buffer, ref int at, ushort value)
    {
        buffer[at++] = (byte)value;
        buffer[at++] = (byte)(value >> 8);
    }

    // The entry is the parameter of WriteAsync, which encodes it.
#pragma warning disable CA2208
    private static ArgumentException Invalid(string message) => new(message, "entry");
#pragma warning restore CA2208

    private static string Format(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Format(DateTime value) => value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);

    private void ThrowIfUnusable()
    {
        ThrowIfDisposed();
        if (_faulted)
        {
            throw new InvalidOperationException("An earlier write to the stream failed, so the file may end inside a record; the writer cannot continue it.");
        }
    }

    private void ThrowIfDisposed()
    {
#if NET
        ObjectDisposedException.ThrowIf(_disposed, this);
#else
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TimeLogWriter));
        }
#endif
    }
}
