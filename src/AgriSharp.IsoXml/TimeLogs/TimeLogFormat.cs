using System;
using System.Globalization;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// The binary format of TimeLog records: the time (int32 milliseconds since midnight, uint16 days since 1980-01-01),
/// the position fields the header logs, a uint8 count and that many pairs of a uint8 value index and an int32 value,
/// all little-endian.
/// </summary>
internal static class TimeLogFormat
{
    /// <summary>The size of a record's time.</summary>
    public const int TimeSize = 6;

    /// <summary>The size of a pair of a value index and a value.</summary>
    public const int PairSize = 5;

    /// <summary>A record refers to a value by one byte, so only the first 256 values can be logged.</summary>
    public const int MaxValues = 256;

    /// <summary>The position fields in record order, with their attribute and size in bytes.</summary>
    public static readonly (string Attribute, TimeLogPositionFields Field, int Size)[] Layout =
    [
        ("A", TimeLogPositionFields.North, 4),
        ("B", TimeLogPositionFields.East, 4),
        ("C", TimeLogPositionFields.Up, 4),
        ("D", TimeLogPositionFields.Status, 1),
        ("E", TimeLogPositionFields.Pdop, 2),
        ("F", TimeLogPositionFields.Hdop, 2),
        ("G", TimeLogPositionFields.Satellites, 1),
        ("H", TimeLogPositionFields.GpsUtcTime, 4),
        ("I", TimeLogPositionFields.GpsUtcDate, 2),
    ];

    /// <summary>The largest number of days since 1980-01-01 a record's time can hold.</summary>
    public const int MaxDays = ushort.MaxValue;

    private static readonly DateTime Epoch = new(1980, 1, 1);

    /// <summary>The date and time of a number of days since 1980-01-01 and milliseconds since midnight.</summary>
    public static DateTime TimeOf(int days, long milliseconds) =>
        Epoch.AddTicks((days * TimeSpan.TicksPerDay) + (milliseconds * TimeSpan.TicksPerMillisecond));

    /// <summary>The whole days from 1980-01-01 to the date of <paramref name="time"/>; negative before 1980.</summary>
    public static long DaysOf(DateTime time)
    {
        // Integer floor division: the tick count exceeds what a double holds exactly.
        var ticks = time.Ticks - Epoch.Ticks;
        return ticks >= 0 ? ticks / TimeSpan.TicksPerDay : -((-ticks - 1) / TimeSpan.TicksPerDay) - 1;
    }

    /// <summary>The whole milliseconds of <paramref name="time"/>, truncated.</summary>
    public static long Milliseconds(TimeSpan time) => time.Ticks / TimeSpan.TicksPerMillisecond;

    /// <summary>
    /// A decimal as the header writes it: its 15 significant digits, without exponent as xs:decimal requires, and with
    /// at most <paramref name="fractionDigits"/> fraction digits, rounded half away from zero.
    /// </summary>
    public static string DecimalText(double value, int fractionDigits = 28) =>
        Math.Round((decimal)value, fractionDigits, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);

    /// <summary>The value a reader gets from <see cref="DecimalText"/>; parsing gives the double nearest the text on every runtime.</summary>
    public static double AsWritten(double value, int fractionDigits = 28) =>
        double.Parse(DecimalText(value, fractionDigits), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    /// <summary>Whether a value has at most <paramref name="fractionDigits"/> fraction digits as the header writes it.</summary>
    public static bool HasFractionDigits(double value, int fractionDigits) =>
        (decimal)value == Math.Round((decimal)value, fractionDigits, MidpointRounding.AwayFromZero);

    /// <summary>An altitude in metres as whole millimetres, rounded half away from zero.</summary>
    public static long Millimetres(double metres) => (long)Math.Round(metres * 1000, MidpointRounding.AwayFromZero);

    /// <summary>Whether an altitude in metres fits the binary field: int32 millimetres.</summary>
    public static bool IsAltitude(double metres) =>
        !double.IsNaN(metres) && Math.Round(metres * 1000, MidpointRounding.AwayFromZero) is >= int.MinValue and <= int.MaxValue;

    // The ranges below are the schema's (TimeLog V4-3 XSD, PTN attributes).

    /// <summary>Whether an altitude in metres fits the header attribute PTN.C: xs:long millimetres.</summary>
    public static bool IsFixedAltitude(double metres) =>
        !double.IsNaN(metres) && Math.Round(metres * 1000, MidpointRounding.AwayFromZero) is >= -9_223_372_036_854_775_808.0 and < 9_223_372_036_854_775_808.0;

    /// <summary>Whether a position status is one of the schema's values 0 to 15.</summary>
    public static bool IsStatus(byte status) => status <= 15;

    /// <summary>Whether a dilution of precision is in the schema's range 0 to 99.9.</summary>
    public static bool IsDop(double dop) => dop is >= 0 and <= 99.9;

    /// <summary>Whether a number of satellites is in the schema's range 0 to 254.</summary>
    public static bool IsSatellites(byte satellites) => satellites <= 254;

    /// <summary>Whether a GPS time in milliseconds is in the schema's range 0 to 4294967294.</summary>
    public static bool IsGpsTime(long milliseconds) => milliseconds is >= 0 and <= 4_294_967_294;

    /// <summary>Whether a GPS date in days since 1980-01-01 is in the schema's range 0 to 65534.</summary>
    public static bool IsGpsDate(long days) => days is >= 0 and <= 65_534;
}
