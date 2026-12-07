using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>Decodes the records of a TimeLog's binary file (see <see cref="TimeLogFormat"/>), once.</summary>
/// <remarks>
/// The standard does not say how to read damaged data. It is handled as isoxml-go does (which states that it reproduces
/// IO-Tool), record for record: after the first record, a time is accepted
/// only on the previous record's day (at most an hour earlier) or up to three days later; otherwise one byte at a time
/// is skipped until such a time follows. Bytes at the end of the file that hold no plausible time are not a record;
/// <see cref="UnreadBytes"/> counts them.
/// </remarks>
internal sealed class TimeLogDecoder(Stream stream, TimeLogHeader header)
{
    private const int MaxEarlierMilliseconds = 3_600_000;
    private const int MaxLaterDays = 3;

    // The largest record: the time, every position field, the count and 255 pairs. Records are decoded without
    // awaiting while that much is buffered, or the rest of the file.
    private const int MaxRecordSize = TimeLogFormat.TimeSize + 24 + 1 + (255 * TimeLogFormat.PairSize);

    private readonly Buffer _buffer = new(stream);
    private bool _hasLast;
    private int _lastMilliseconds;
    private int _lastDays;
    private int _skipped;

    /// <summary>The bytes at the end of the file that held no plausible record; known once decoding has ended.</summary>
    public long UnreadBytes { get; private set; }

    /// <summary>Whether decoding has ended: at the end of the file, or after a truncated record.</summary>
    public bool IsDone { get; private set; }

    /// <summary>Reads from the file until the largest possible record is buffered, or the rest of the file.</summary>
    public async ValueTask FillAsync(CancellationToken cancellationToken) =>
        _ = await _buffer.EnsureAsync(MaxRecordSize, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Decodes the next record from the buffer; <see langword="false"/> when the buffer needs <see cref="FillAsync"/>
    /// first, or decoding has ended (<see cref="IsDone"/>).
    /// </summary>
    public bool TryDecode([NotNullWhen(true)] out TimeLogRecord? record)
    {
        record = null;
        var buffer = _buffer;
        if (IsDone || (buffer.Available < MaxRecordSize && !buffer.AtEnd))
        {
            return false;
        }

        int milliseconds;
        int days;
        while (true)
        {
            if (buffer.Available < TimeLogFormat.TimeSize)
            {
                UnreadBytes = _skipped + buffer.Available;
                IsDone = true;
                return false;
            }

            milliseconds = buffer.Int32(0);
            days = buffer.UInt16(4);
            if (!_hasLast || IsPlausible(milliseconds, days, _lastMilliseconds, _lastDays))
            {
                break;
            }

            buffer.Skip(1);
            _skipped++;
            if (buffer.Available < MaxRecordSize && !buffer.AtEnd)
            {
                return false;
            }
        }

        var skipped = _skipped;
        _skipped = 0;
        var offset = buffer.Offset;
        buffer.Skip(TimeLogFormat.TimeSize);
        var issue = skipped > 0 ? TimeLogIssue.SkippedBytes : TimeLogIssue.None;
        if (_hasLast && days == _lastDays)
        {
            issue |= milliseconds == _lastMilliseconds ? TimeLogIssue.SameTime
                : milliseconds < _lastMilliseconds ? TimeLogIssue.EarlierTime
                : TimeLogIssue.None;
        }

        _hasLast = true;
        _lastMilliseconds = milliseconds;
        _lastDays = days;

        var position = new RawPosition(header);
        var truncated = false;
        foreach (var (_, field, size) in TimeLogFormat.Layout)
        {
            if ((header.LoggedFields & field) == 0)
            {
                continue;
            }

            if (buffer.Available < size)
            {
                truncated = true;
                break;
            }

            position.Read(field, buffer);
            buffer.Skip(size);
        }

        var values = Array.Empty<TimeLogValue>();
        if (!truncated && buffer.Available < 1)
        {
            truncated = true;
        }
        else if (!truncated)
        {
            var count = buffer.Byte(0);
            buffer.Skip(1);
            values = count == 0 ? values : new TimeLogValue[count];
            var read = 0;
            while (read < count)
            {
                if (buffer.Available < TimeLogFormat.PairSize)
                {
                    truncated = true;
                    break;
                }

                var index = buffer.Byte(0);
                var value = buffer.Int32(1);
                buffer.Skip(TimeLogFormat.PairSize);
                if (index >= header.ValueDefinitions.Count)
                {
                    issue |= TimeLogIssue.InvalidValueIndex;
                    break;
                }

                values[read++] = new TimeLogValue(header.ValueDefinitions[index], value);
            }

            if (read < count)
            {
                Array.Resize(ref values, read);
            }
        }

        record = position.ToRecord(offset, TimeLogFormat.TimeOf(days, milliseconds), values, truncated ? issue | TimeLogIssue.Truncated : issue, skipped);
        IsDone = truncated;
        return true;
    }

    // Int32 arithmetic that wraps, as the reference decoders' does.
    private static bool IsPlausible(int milliseconds, int days, int lastMilliseconds, int lastDays) =>
        days >= lastDays && days <= lastDays + MaxLaterDays
        && (days != lastDays || milliseconds >= unchecked(lastMilliseconds - MaxEarlierMilliseconds));

    /// <summary>The position fields of one record, logged or fixed by the header.</summary>
    /// <remarks>One field per value rather than a copy of <see cref="FixedPositionValues"/> for each field read.</remarks>
    private struct RawPosition
    {
        private TimeLogPositionFields _fields;
        private double _north;
        private double _east;
        private long _up;
        private byte _status;
        private double _pdop;
        private double _hdop;
        private byte _satellites;
        private uint _gpsUtcTime;
        private ushort _gpsUtcDate;

        public RawPosition(TimeLogHeader header)
        {
            _fields = header.FixedFields;
            var fixedValues = header.FixedPosition;
            _north = fixedValues.North;
            _east = fixedValues.East;
            _up = fixedValues.Up;
            _status = fixedValues.Status;
            _pdop = fixedValues.Pdop;
            _hdop = fixedValues.Hdop;
            _satellites = fixedValues.Satellites;
            _gpsUtcTime = fixedValues.GpsUtcTime;
            _gpsUtcDate = fixedValues.GpsUtcDate;
        }

        public void Read(TimeLogPositionFields field, Buffer buffer)
        {
            switch (field)
            {
                case TimeLogPositionFields.North: _north = buffer.Int32(0) / 1e7; break;
                case TimeLogPositionFields.East: _east = buffer.Int32(0) / 1e7; break;
                case TimeLogPositionFields.Up: _up = buffer.Int32(0); break;
                case TimeLogPositionFields.Status: _status = buffer.Byte(0); break;
                case TimeLogPositionFields.Pdop: _pdop = buffer.UInt16(0) / 10.0; break;
                case TimeLogPositionFields.Hdop: _hdop = buffer.UInt16(0) / 10.0; break;
                case TimeLogPositionFields.Satellites: _satellites = buffer.Byte(0); break;
                case TimeLogPositionFields.GpsUtcTime: _gpsUtcTime = buffer.UInt32(0); break;
                default: _gpsUtcDate = buffer.UInt16(0); break;
            }

            _fields |= field;
        }

        public readonly TimeLogRecord ToRecord(long offset, DateTime time, IReadOnlyList<TimeLogValue> values, TimeLogIssue issue, int skipped) => new(
            offset,
            time,
            Has(TimeLogPositionFields.North) && Has(TimeLogPositionFields.East)
                ? new GeoPosition(_north, _east, Has(TimeLogPositionFields.Up) ? _up : null)
                : null,
            Has(TimeLogPositionFields.Status) ? (IsoPositionStatus)_status : null,
            Has(TimeLogPositionFields.Pdop) ? _pdop : null,
            Has(TimeLogPositionFields.Hdop) ? _hdop : null,
            Has(TimeLogPositionFields.Satellites) ? _satellites : null,
            Has(TimeLogPositionFields.GpsUtcTime) && Has(TimeLogPositionFields.GpsUtcDate)
                ? DateTime.SpecifyKind(TimeLogFormat.TimeOf(_gpsUtcDate, _gpsUtcTime), DateTimeKind.Utc)
                : null,
            values,
            issue,
            skipped);

        private readonly bool Has(TimeLogPositionFields field) => (_fields & field) != 0;
    }

    /// <summary>A read buffer over the binary file that can look ahead, for resynchronising byte by byte.</summary>
    private sealed class Buffer(Stream stream)
    {
        private readonly byte[] _data = new byte[64 * 1024];
        private int _start;
        private int _end;
        private bool _endOfStream;

        /// <summary>The position in the file of the next unread byte.</summary>
        public long Offset { get; private set; }

        /// <summary>The bytes read from the file but not consumed yet.</summary>
        public int Available => _end - _start;

        /// <summary>Whether the whole rest of the file is buffered.</summary>
        public bool AtEnd => _endOfStream;

        /// <summary>Makes <paramref name="count"/> bytes available; returns <see langword="false"/> at the end of the file.</summary>
        public async ValueTask<bool> EnsureAsync(int count, CancellationToken cancellationToken)
        {
            if (_end - _start >= count)
            {
                return true;
            }

            if (_start > 0)
            {
                System.Buffer.BlockCopy(_data, _start, _data, 0, _end - _start);
                _end -= _start;
                _start = 0;
            }

            while (_end - _start < count && !_endOfStream)
            {
                var read = await stream.ReadChunkAsync(_data, _end, _data.Length - _end, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    _endOfStream = true;
                }

                _end += read;
            }

            return _end - _start >= count;
        }

        public void Skip(int count)
        {
            _start += count;
            Offset += count;
        }

        public byte Byte(int at) => _data[_start + at];

        public ushort UInt16(int at) => (ushort)(_data[_start + at] | (_data[_start + at + 1] << 8));

        public uint UInt32(int at) =>
            _data[_start + at] | ((uint)_data[_start + at + 1] << 8) | ((uint)_data[_start + at + 2] << 16) | ((uint)_data[_start + at + 3] << 24);

        public int Int32(int at) => unchecked((int)UInt32(at));
    }
}
