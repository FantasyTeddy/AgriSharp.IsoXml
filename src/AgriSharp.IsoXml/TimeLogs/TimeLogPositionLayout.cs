using System;
using System.Collections.Generic;
using System.Globalization;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>Whether a TimeLog's records hold a position field (see <see cref="TimeLogField{T}"/>).</summary>
public enum TimeLogFieldState
{
    /// <summary>The records have no value for the field.</summary>
    Absent,

    /// <summary>Each record holds its own value for the field.</summary>
    Logged,

    /// <summary>The header gives one value for the field, which applies to every record.</summary>
    Fixed,
}

/// <summary>
/// One position field of a TimeLog header (an attribute of its <c>PTN</c> element): absent, logged in every record
/// (the attribute is empty), or fixed by the header (the attribute holds the value). Create one with
/// <see cref="TimeLogField.Logged"/>, <see cref="TimeLogField.Fixed{T}(T)"/> or <see cref="TimeLogField.Absent"/>, the
/// default.
/// </summary>
/// <typeparam name="T">The type of the field's value.</typeparam>
public readonly struct TimeLogField<T> : IEquatable<TimeLogField<T>>
    where T : struct
{
    private readonly T _value;

    internal TimeLogField(TimeLogFieldState state, T value)
    {
        State = state;
        _value = value;
    }

    /// <summary>Whether the field is absent, logged or fixed.</summary>
    public TimeLogFieldState State { get; }

    /// <summary>The value the header gives, if the field is <see cref="TimeLogFieldState.Fixed"/>; otherwise <see langword="null"/>.</summary>
    public T? FixedValue => State == TimeLogFieldState.Fixed ? _value : null;

    /// <summary>Converts <see cref="TimeLogField.Logged"/> or <see cref="TimeLogField.Absent"/> to a field of any type, e.g. <c>Latitude = TimeLogField.Logged</c>.</summary>
#pragma warning disable CA2225 // TimeLogField.Logged and TimeLogField.Absent are the named alternatives.
    public static implicit operator TimeLogField<T>(TimeLogFieldWithoutValue field) => new(field.State, default);
#pragma warning restore CA2225

    /// <summary>Whether two fields have the same state and, if fixed, the same value.</summary>
    public static bool operator ==(TimeLogField<T> left, TimeLogField<T> right) => left.Equals(right);

    /// <summary>Whether two fields differ in their state or fixed value.</summary>
    public static bool operator !=(TimeLogField<T> left, TimeLogField<T> right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(TimeLogField<T> other) => State == other.State && EqualityComparer<T>.Default.Equals(_value, other._value);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is TimeLogField<T> other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => (State, _value).GetHashCode();

    /// <summary>Formats the field, e.g. <c>Logged</c> or <c>Fixed(4)</c>.</summary>
    public override string ToString() =>
        State == TimeLogFieldState.Fixed ? "Fixed(" + string.Format(CultureInfo.InvariantCulture, "{0}", _value) + ")" : State.ToString();
}

/// <summary>Creates the position fields of a TimeLog header.</summary>
public static class TimeLogField
{
    /// <summary>A field each record holds its own value for; e.g. <c>Latitude = TimeLogField.Logged</c>.</summary>
    public static TimeLogFieldWithoutValue Logged => new(TimeLogFieldState.Logged);

    /// <summary>A field the records have no value for; the same as not setting it.</summary>
    public static TimeLogFieldWithoutValue Absent => default;

    /// <summary>A field the header gives one value for, which applies to every record; e.g. <c>Status = TimeLogField.Fixed(IsoPositionStatus.ManualInput)</c>.</summary>
    /// <param name="value">The value.</param>
    public static TimeLogField<T> Fixed<T>(T value)
        where T : struct => new(TimeLogFieldState.Fixed, value);
}

/// <summary>
/// A logged or absent field, of no particular type: <see cref="TimeLogField.Logged"/> or
/// <see cref="TimeLogField.Absent"/>, which convert to a <see cref="TimeLogField{T}"/> of any type.
/// </summary>
public readonly struct TimeLogFieldWithoutValue : IEquatable<TimeLogFieldWithoutValue>
{
    internal TimeLogFieldWithoutValue(TimeLogFieldState state)
    {
        State = state;
    }

    /// <summary><see cref="TimeLogFieldState.Logged"/> or <see cref="TimeLogFieldState.Absent"/>.</summary>
    public TimeLogFieldState State { get; }

    /// <summary>Whether two fields have the same state.</summary>
    public static bool operator ==(TimeLogFieldWithoutValue left, TimeLogFieldWithoutValue right) => left.Equals(right);

    /// <summary>Whether two fields have different states.</summary>
    public static bool operator !=(TimeLogFieldWithoutValue left, TimeLogFieldWithoutValue right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(TimeLogFieldWithoutValue other) => State == other.State;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is TimeLogFieldWithoutValue other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => (int)State;

    /// <inheritdoc/>
    public override string ToString() => State.ToString();
}

/// <summary>
/// The position fields of a TimeLog's records (the header's <c>PTN</c> element): for each field, whether it is absent,
/// logged in every record or fixed by the header. Fields that are not set are absent, e.g.
/// <c>new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Logged }</c>.
/// </summary>
/// <remarks>
/// The schema requires the latitude, longitude and status if any field is present; <see cref="TimeLogHeader"/> checks
/// this, and the ranges of fixed values, when it is created.
/// </remarks>
public sealed class TimeLogPositionLayout
{
    /// <summary>The latitude in degrees, -90 to 90. ISO: PTN.A <c>PositionNorth</c>.</summary>
    public TimeLogField<double> Latitude { get; init; }

    /// <summary>The longitude in degrees, -180 to 180. ISO: PTN.B <c>PositionEast</c>.</summary>
    public TimeLogField<double> Longitude { get; init; }

    /// <summary>
    /// The altitude in millimetres (the unit according to the implementations we know), e.g.
    /// <c>TimeLogField.Fixed(432_100L)</c>. A fixed value can be any <see cref="long"/> (<c>xs:long</c>); a logged value
    /// must fit the binary field, an <see cref="int"/>. ISO: PTN.C <c>PositionUp</c>.
    /// </summary>
    public TimeLogField<long> Altitude { get; init; }

    /// <summary>How the position was determined. ISO: PTN.D <c>PositionStatus</c>.</summary>
    public TimeLogField<IsoPositionStatus> PositionStatus { get; init; }

    /// <summary>The position dilution of precision, 0 to 99.9. ISO: PTN.E <c>PDOP</c>.</summary>
    public TimeLogField<double> Pdop { get; init; }

    /// <summary>The horizontal dilution of precision, 0 to 99.9. ISO: PTN.F <c>HDOP</c>.</summary>
    public TimeLogField<double> Hdop { get; init; }

    /// <summary>The number of satellites, 0 to 254. ISO: PTN.G <c>NumberOfSatellites</c>.</summary>
    public TimeLogField<byte> Satellites { get; init; }

    /// <summary>
    /// The GPS time since midnight UTC; the file holds whole milliseconds, so a fixed value must be one (a logged value
    /// is cut to whole milliseconds, as record times are). ISO: PTN.H <c>GpsUtcTime</c>. A record's
    /// <see cref="TimeLogRecord.GpsUtcTime"/> combines it with <see cref="GpsUtcDate"/>.
    /// </summary>
    public TimeLogField<TimeSpan> GpsUtcTime { get; init; }

    /// <summary>
    /// The GPS date, a date without time of day with <see cref="DateTimeKind.Utc"/>; the file holds days since
    /// 1980-01-01. ISO: PTN.I <c>GpsUtcDate</c>.
    /// </summary>
    public TimeLogField<DateTime> GpsUtcDate { get; init; }

    /// <summary>Whether every field is absent, so the header has no <c>PTN</c> element.</summary>
    public bool IsEmpty => Fields == TimeLogPositionFields.None;

    /// <summary>The fields that are logged.</summary>
    internal TimeLogPositionFields LoggedFields => FieldsIn(TimeLogFieldState.Logged);

    /// <summary>The fields that are fixed.</summary>
    internal TimeLogPositionFields FixedFields => FieldsIn(TimeLogFieldState.Fixed);

    /// <summary>The fields that are present.</summary>
    internal TimeLogPositionFields Fields => LoggedFields | FixedFields;

    /// <summary>
    /// The fixed values in the units of the file, as the header's XML holds them: latitude and longitude with at most
    /// the schema's nine fraction digits, decimals as the 15 significant digits written, and the GPS time in whole
    /// milliseconds. The values must be in range.
    /// </summary>
    internal FixedPositionValues FixedValues => new(
        Latitude.FixedValue is { } latitude ? TimeLogFormat.AsWritten(latitude, 9) : 0,
        Longitude.FixedValue is { } longitude ? TimeLogFormat.AsWritten(longitude, 9) : 0,
        Altitude.FixedValue ?? 0,
        (byte)(PositionStatus.FixedValue ?? 0),
        Pdop.FixedValue is { } pdop ? TimeLogFormat.AsWritten(pdop) : 0,
        Hdop.FixedValue is { } hdop ? TimeLogFormat.AsWritten(hdop) : 0,
        Satellites.FixedValue ?? 0,
        GpsUtcTime.FixedValue is { } time ? (uint)TimeLogFormat.Milliseconds(time) : 0,
        GpsUtcDate.FixedValue is { } date ? (ushort)TimeLogFormat.DaysOf(date) : (ushort)0);

    /// <summary>The state of one field.</summary>
    internal TimeLogFieldState StateOf(TimeLogPositionFields field) => field switch
    {
        TimeLogPositionFields.North => Latitude.State,
        TimeLogPositionFields.East => Longitude.State,
        TimeLogPositionFields.Up => Altitude.State,
        TimeLogPositionFields.Status => PositionStatus.State,
        TimeLogPositionFields.Pdop => Pdop.State,
        TimeLogPositionFields.Hdop => Hdop.State,
        TimeLogPositionFields.Satellites => Satellites.State,
        TimeLogPositionFields.GpsUtcTime => GpsUtcTime.State,
        TimeLogPositionFields.GpsUtcDate => GpsUtcDate.State,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a single position field."),
    };

    /// <summary>The layout of fields read from a header, with their fixed values in the units of the file.</summary>
    internal static TimeLogPositionLayout From(TimeLogPositionFields logged, TimeLogPositionFields fixedFields, FixedPositionValues values)
    {
        TimeLogField<T> Field<T>(TimeLogPositionFields field, T value)
            where T : struct =>
            (logged & field) != 0 ? TimeLogField.Logged
            : (fixedFields & field) != 0 ? TimeLogField.Fixed(value)
            : default;

        return new TimeLogPositionLayout
        {
            Latitude = Field(TimeLogPositionFields.North, values.North),
            Longitude = Field(TimeLogPositionFields.East, values.East),
            Altitude = Field(TimeLogPositionFields.Up, values.Up),
            PositionStatus = Field(TimeLogPositionFields.Status, (IsoPositionStatus)values.Status),
            Pdop = Field(TimeLogPositionFields.Pdop, values.Pdop),
            Hdop = Field(TimeLogPositionFields.Hdop, values.Hdop),
            Satellites = Field(TimeLogPositionFields.Satellites, values.Satellites),
            GpsUtcTime = Field(TimeLogPositionFields.GpsUtcTime, TimeSpan.FromTicks(values.GpsUtcTime * TimeSpan.TicksPerMillisecond)),
            GpsUtcDate = Field(TimeLogPositionFields.GpsUtcDate, DateTime.SpecifyKind(TimeLogFormat.TimeOf(values.GpsUtcDate, 0), DateTimeKind.Utc)),
        };
    }

    private TimeLogPositionFields FieldsIn(TimeLogFieldState state)
    {
        var fields = TimeLogPositionFields.None;
        foreach (var (_, field, _) in TimeLogFormat.Layout)
        {
            if (StateOf(field) == state)
            {
                fields |= field;
            }
        }

        return fields;
    }
}

/// <summary>The position fields of a TimeLog record (the attributes of the header's <c>PTN</c>), in record order.</summary>
[Flags]
internal enum TimeLogPositionFields
{
    None = 0,
    North = 1 << 0,
    East = 1 << 1,
    Up = 1 << 2,
    Status = 1 << 3,
    Pdop = 1 << 4,
    Hdop = 1 << 5,
    Satellites = 1 << 6,
    GpsUtcTime = 1 << 7,
    GpsUtcDate = 1 << 8,
}

/// <summary>The position values a header fixes for every record, in the units of the file.</summary>
internal readonly record struct FixedPositionValues(
    double North,
    double East,
    long Up,
    byte Status,
    double Pdop,
    double Hdop,
    byte Satellites,
    uint GpsUtcTime,
    ushort GpsUtcDate);
