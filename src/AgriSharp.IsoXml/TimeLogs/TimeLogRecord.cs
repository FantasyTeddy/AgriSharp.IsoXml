using System;
using System.Collections.Generic;
using System.Globalization;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// What is wrong with a TimeLog record; a record can have several issues. Reading goes on after each, except after
/// <see cref="Truncated"/>. The reader's <see cref="IsoXmlResult.Diagnostics"/> sum them up for the whole file.
/// </summary>
[Flags]
public enum TimeLogIssue
{
    /// <summary>The record is well-formed.</summary>
    None = 0,

    /// <summary>
    /// Bytes before the record were skipped (see <see cref="TimeLogRecord.SkippedBytes"/>): they did not start with a
    /// plausible time, so the data in between is damaged. A record's time is plausible on the previous record's day,
    /// at most an hour earlier, or up to three days later. The standard does not define this rule; it is the one of
    /// isoxml-go, which states that it reproduces IO-Tool.
    /// </summary>
    SkippedBytes = 1,

    /// <summary>The record has the same time as the previous one.</summary>
    SameTime = 2,

    /// <summary>The record's time is earlier than the previous record's, on the same day.</summary>
    EarlierTime = 4,

    /// <summary>The file ends inside the record, which holds what could be read; it is the last record.</summary>
    Truncated = 8,

    /// <summary>
    /// The record refers to a value the header does not define. It holds the values before that one; reading goes on
    /// with the next plausible record.
    /// </summary>
    InvalidValueIndex = 16,
}

/// <summary>A value logged in a TimeLog record, as stored: the raw value, before scaling by its DDI's resolution.</summary>
public readonly struct TimeLogValue : IEquatable<TimeLogValue>
{
    internal TimeLogValue(TimeLogValueDefinition definition, int value)
    {
        Definition = definition;
        Value = value;
    }

    /// <summary>The value's definition in the header.</summary>
    public TimeLogValueDefinition Definition { get; }

    /// <summary>The raw value.</summary>
    public int Value { get; }

    /// <summary>Whether two values are equal: the same definition (the same instance) and the same raw value.</summary>
    public static bool operator ==(TimeLogValue left, TimeLogValue right) => left.Equals(right);

    /// <summary>Whether two values differ in their definition or raw value.</summary>
    public static bool operator !=(TimeLogValue left, TimeLogValue right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(TimeLogValue other) => ReferenceEquals(Definition, other.Definition) && Value == other.Value;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is TimeLogValue other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => (Definition, Value).GetHashCode();

    /// <summary>Formats the value with its definition, e.g. <c>DLV 0: DDI 0043 (DET1) = 5</c>.</summary>
    public override string ToString() => Definition + " = " + Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// A record of a TimeLog: its time, its position and the values logged in it. A record holds only the values that
/// changed or were due; <see cref="TimeLogReader.ReadStatesAsync"/> carries the others forward.
/// </summary>
public sealed class TimeLogRecord
{
    internal TimeLogRecord(
        long offset,
        DateTime time,
        GeoPosition? position,
        IsoPositionStatus? positionStatus,
        double? pdop,
        double? hdop,
        byte? satellites,
        DateTime? gpsUtcTime,
        IReadOnlyList<TimeLogValue> values,
        TimeLogIssue issue,
        int skippedBytes)
    {
        ByteOffset = offset;
        Time = time;
        Position = position;
        PositionStatus = positionStatus;
        Pdop = pdop;
        Hdop = hdop;
        Satellites = satellites;
        GpsUtcTime = gpsUtcTime;
        Values = values;
        Issue = issue;
        SkippedBytes = skippedBytes;
    }

    /// <summary>The position of the record in the binary file, in bytes.</summary>
    public long ByteOffset { get; }

    /// <summary>
    /// The time of the record, as the task controller's clock showed it, with <see cref="DateTimeKind.Unspecified"/>: the
    /// file does not state the clock's time zone. Implementations report that task controllers log local time, and some
    /// writers UTC; the times of the task's <c>TIM</c> elements in the task data are usually on the same clock. Use
    /// <c>new DateTimeOffset(record.Time, offset)</c> once the offset is known.
    /// </summary>
    public DateTime Time { get; }

    /// <summary>
    /// The position, or <see langword="null"/> if the TimeLog logs no latitude and longitude, or the record was
    /// truncated before them. The altitude is given if it is logged.
    /// </summary>
    public GeoPosition? Position { get; }

    /// <summary>How the position was determined, if logged.</summary>
    public IsoPositionStatus? PositionStatus { get; }

    /// <summary>The position dilution of precision, if logged.</summary>
    public double? Pdop { get; }

    /// <summary>The horizontal dilution of precision, if logged.</summary>
    public double? Hdop { get; }

    /// <summary>The number of satellites, if logged.</summary>
    public byte? Satellites { get; }

    /// <summary>
    /// The GPS time (PTN <c>GpsUtcTime</c> and <c>GpsUtcDate</c>), with <see cref="DateTimeKind.Utc"/>, if both are logged or
    /// fixed by the header.
    /// </summary>
    public DateTime? GpsUtcTime { get; }

    /// <summary>The values logged in the record, in the order they are stored.</summary>
    public IReadOnlyList<TimeLogValue> Values { get; }

    /// <summary>What is wrong with the record, if anything; e.g. <c>record.Issue.HasFlag(TimeLogIssue.EarlierTime)</c>.</summary>
    public TimeLogIssue Issue { get; }

    /// <summary>The number of damaged bytes skipped before the record.</summary>
    public int SkippedBytes { get; }

    /// <summary>
    /// Gets the raw value logged in this record for <paramref name="definition"/>, one of the header's <see cref="TimeLogHeader.ValueDefinitions"/>. If the
    /// record logs it twice, the later value counts.
    /// </summary>
    /// <returns>Whether the record logs the value.</returns>
    public bool TryGetValue(TimeLogValueDefinition definition, out int value)
    {
        Guard.NotNull(definition);
        for (var i = Values.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(Values[i].Definition, definition))
            {
                value = Values[i].Value;
                return true;
            }
        }

        value = 0;
        return false;
    }
}

/// <summary>
/// The state after a TimeLog record: the record, the last known position, and the last known value for each of the
/// header's value definitions, up to and including the record. The other position fields (status, dilutions of precision,
/// satellites, GPS time) are those of <see cref="Record"/>.
/// </summary>
/// <remarks>A state does not change when later records are read, so states can be kept, e.g. in a list.</remarks>
public sealed class TimeLogState
{
    private readonly TimeLogHeader _header;
    private readonly int[] _values;
    private readonly bool[] _known;

    internal TimeLogState(TimeLogHeader header, TimeLogRecord record, GeoPosition? position, int[] values, bool[] known)
    {
        _header = header;
        Record = record;
        Position = position;
        _values = values;
        _known = known;
    }

    /// <summary>The record this state follows.</summary>
    public TimeLogRecord Record { get; }

    /// <summary>The time of the record.</summary>
    public DateTime Time => Record.Time;

    /// <summary>The position of the last record that had one, or <see langword="null"/> if none had yet.</summary>
    public GeoPosition? Position { get; }

    /// <summary>Gets the last known raw value for <paramref name="definition"/>, one of the header's <see cref="TimeLogHeader.ValueDefinitions"/>.</summary>
    /// <returns>Whether a value was logged for it up to this record.</returns>
    public bool TryGetValue(TimeLogValueDefinition definition, out int value)
    {
        Guard.NotNull(definition);
        var index = definition.Index;
        if (index < _values.Length && ReferenceEquals(_header.ValueDefinitions[index], definition) && _known[index])
        {
            value = _values[index];
            return true;
        }

        value = 0;
        return false;
    }
}
