using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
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

    /// <summary>The bytes at the end of the file that held no plausible record; known once decoding has ended.</summary>
    public long UnreadBytes { get; private set; }

    public async IAsyncEnumerable<TimeLogRecord> DecodeAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var buffer = new Buffer(stream);
        var hasLast = false;
        var lastMilliseconds = 0;
        var lastDays = 0;
        while (await buffer.EnsureAsync(1, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var skipped = 0;
            int milliseconds;
            int days;
            while (true)
            {
                if (!await buffer.EnsureAsync(TimeLogFormat.TimeSize, cancellationToken).ConfigureAwait(false))
                {
                    UnreadBytes = skipped + buffer.Available;
                    yield break;
                }

                milliseconds = buffer.Int32(0);
                days = buffer.UInt16(4);
                if (!hasLast || IsPlausible(milliseconds, days, lastMilliseconds, lastDays))
                {
                    break;
                }

                buffer.Skip(1);
                skipped++;
            }

            var offset = buffer.Offset;
            buffer.Skip(TimeLogFormat.TimeSize);
            var issue = skipped > 0 ? TimeLogIssue.SkippedBytes : TimeLogIssue.None;
            if (hasLast && days == lastDays)
            {
                issue |= milliseconds == lastMilliseconds ? TimeLogIssue.SameTime
                    : milliseconds < lastMilliseconds ? TimeLogIssue.EarlierTime
                    : TimeLogIssue.None;
            }

            hasLast = true;
            lastMilliseconds = milliseconds;
            lastDays = days;

            var position = new RawPosition(header);
            var truncated = false;
            foreach (var (_, field, size) in TimeLogFormat.Layout)
            {
                if ((header.LoggedPositionFields & field) == 0)
                {
                    continue;
                }

                if (!await buffer.EnsureAsync(size, cancellationToken).ConfigureAwait(false))
                {
                    truncated = true;
                    break;
                }

                position.Read(field, buffer);
                buffer.Skip(size);
            }

            var values = Array.Empty<TimeLogValue>();
            if (!truncated && !await buffer.EnsureAsync(1, cancellationToken).ConfigureAwait(false))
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
                    if (!await buffer.EnsureAsync(TimeLogFormat.PairSize, cancellationToken).ConfigureAwait(false))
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

            yield return position.ToRecord(offset, TimeLogFormat.TimeOf(days, milliseconds), values, truncated ? issue | TimeLogIssue.Truncated : issue, skipped);
            if (truncated)
            {
                yield break;
            }
        }
    }

    // Int32 arithmetic that wraps, as the reference decoders' does.
    private static bool IsPlausible(int milliseconds, int days, int lastMilliseconds, int lastDays) =>
        days >= lastDays && days <= lastDays + MaxLaterDays
        && (days != lastDays || milliseconds >= unchecked(lastMilliseconds - MaxEarlierMilliseconds));

    /// <summary>The position fields of one record, logged or fixed by the header.</summary>
    private struct RawPosition(TimeLogHeader header)
    {
        private TimeLogPositionFields _fields = header.FixedPositionFields;
        private FixedPositionValues _values = header.FixedPosition;

        public void Read(TimeLogPositionFields field, Buffer buffer)
        {
            _values = field switch
            {
                TimeLogPositionFields.North => _values with { North = buffer.Int32(0) / 1e7 },
                TimeLogPositionFields.East => _values with { East = buffer.Int32(0) / 1e7 },
                TimeLogPositionFields.Up => _values with { Up = buffer.Int32(0) },
                TimeLogPositionFields.Status => _values with { Status = buffer.Byte(0) },
                TimeLogPositionFields.Pdop => _values with { Pdop = buffer.UInt16(0) / 10.0 },
                TimeLogPositionFields.Hdop => _values with { Hdop = buffer.UInt16(0) / 10.0 },
                TimeLogPositionFields.Satellites => _values with { Satellites = buffer.Byte(0) },
                TimeLogPositionFields.GpsUtcTime => _values with { GpsUtcTime = buffer.UInt32(0) },
                _ => _values with { GpsUtcDate = buffer.UInt16(0) },
            };
            _fields |= field;
        }

        public readonly TimeLogRecord ToRecord(long offset, DateTime time, IReadOnlyList<TimeLogValue> values, TimeLogIssue issue, int skipped) => new(
            offset,
            new IsoDateTime(time),
            Has(TimeLogPositionFields.North) && Has(TimeLogPositionFields.East)
                ? new GeoPosition(_values.North, _values.East, Has(TimeLogPositionFields.Up) ? _values.Up / 1000.0 : null)
                : null,
            Has(TimeLogPositionFields.Status) ? (IsoPositionStatus)_values.Status : null,
            Has(TimeLogPositionFields.Pdop) ? _values.Pdop : null,
            Has(TimeLogPositionFields.Hdop) ? _values.Hdop : null,
            Has(TimeLogPositionFields.Satellites) ? _values.Satellites : null,
            Has(TimeLogPositionFields.GpsUtcTime) && Has(TimeLogPositionFields.GpsUtcDate)
                ? new IsoDateTime(TimeLogFormat.TimeOf(_values.GpsUtcDate, _values.GpsUtcTime), TimeSpan.Zero)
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
