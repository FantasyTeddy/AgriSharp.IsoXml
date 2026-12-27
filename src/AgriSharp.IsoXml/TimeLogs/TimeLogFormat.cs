using System;
using System.Globalization;
using System.Linq;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// The binary format of TimeLog records: the time (int32 milliseconds since midnight, uint16 days since 1980-01-01),
/// the position fields the header logs, a uint8 count and that many pairs of a uint8 value index and an int32 value,
/// all little-endian.
/// </summary>
internal static class TimeLogFormat
{
    private const int MaxEarlierMilliseconds = 3_600_000;
    private const int MaxLaterDays = 3;

    /// <summary>
    /// Whether a record's time can follow the previous record's, as readers that follow isoxml-go (which states that it
    /// reproduces IO-Tool) decide: on the same day at most an hour earlier, or up to three days later. A reader skips a
    /// time that cannot as damaged data; the writer refuses it. Int32 arithmetic that wraps, as the reference decoders'
    /// does.
    /// </summary>
    public static bool CanFollow(int milliseconds, int days, int lastMilliseconds, int lastDays) =>
        days >= lastDays && days <= lastDays + MaxLaterDays
        && (days != lastDays || milliseconds >= unchecked(lastMilliseconds - MaxEarlierMilliseconds));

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

    /// <summary>
    /// The size of the largest record: the time, every position field, the count of values, and as many pairs as one
    /// byte counts. Declared after <see cref="Layout"/>, which it is computed from.
    /// </summary>
    public static readonly int MaxRecordSize = TimeSize + Layout.Sum(f => f.Size) + 1 + (byte.MaxValue * PairSize);

    /// <summary>All position fields.</summary>
    public static readonly TimeLogPositionFields EveryField = Layout.Aggregate(TimeLogPositionFields.None, (all, f) => all | f.Field);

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
    /// at most <paramref name="fractionDigits"/> fraction digits, rounded half away from zero, without trailing zeros.
    /// </summary>
    public static string DecimalText(double value, int fractionDigits = 28) =>
        DecimalOf.Normalize(Math.Round(DecimalOf.Double(value), fractionDigits, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The value a reader on this runtime gets from <see cref="DecimalText"/>. .NET Core 3.0 and later parse the double
    /// nearest the text; .NET Framework parses some texts one unit in the last place off.
    /// </summary>
    public static double AsWritten(double value, int fractionDigits = 28) =>
        double.Parse(DecimalText(value, fractionDigits), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    /// <summary>Whether an altitude in millimetres fits the binary field: int32.</summary>
    public static bool IsAltitude(long millimetres) => millimetres is >= int.MinValue and <= int.MaxValue;

    // The ranges below are the schema's (TimeLog V4-3 XSD, PTN attributes).

    /// <summary>Whether a latitude is in the schema's range -90 to 90 degrees.</summary>
    public static bool IsLatitude(double degrees) => degrees is >= -90 and <= 90;

    /// <summary>Whether a longitude is in the schema's range -180 to 180 degrees.</summary>
    public static bool IsLongitude(double degrees) => degrees is >= -180 and <= 180;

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

    /// <summary>
    /// Whether the first record of a binary file holds every position field although its header leaves none to the
    /// records: the record fits that layout, with a possible position, and does not fit the header's, the time and the
    /// values only. ADAPT's ISOv4Plugin tells such files, found in sets of versions before 3, by comparing the days of
    /// the first two records in the full layout; records of the header's layout can pass that by chance.
    /// </summary>
    /// <param name="start">The start of the file: <see cref="MaxRecordSize"/> + <see cref="TimeSize"/> bytes, or the whole file if it is shorter.</param>
    /// <param name="valueDefinitions">The number of values the header defines.</param>
    public static bool StartsWithEveryField(ArraySegment<byte> start, int valueDefinitions)
    {
        const int NotAvailable = int.MaxValue;
        if (!FirstRecordFits(start, Layout.Sum(f => f.Size), valueDefinitions) || FirstRecordFits(start, 0, valueDefinitions))
        {
            return false;
        }

        var (north, east) = (Int32(start, TimeSize), Int32(start, TimeSize + 4));
        return (north == NotAvailable || IsLatitude(north / 1e7))
            && (east == NotAvailable || IsLongitude(east / 1e7))
            && IsStatus(start.Array![start.Offset + TimeSize + 12]);
    }

    /// <summary>
    /// Whether the first record can have position fields of <paramref name="positionSize"/> bytes: its time is one, the
    /// header defines its values, and a time that can follow comes next, or the end of the file.
    /// </summary>
    private static bool FirstRecordFits(ArraySegment<byte> start, int positionSize, int valueDefinitions)
    {
        const int MillisecondsPerDay = 86_400_000;
        var countAt = TimeSize + positionSize;
        if (start.Count <= countAt)
        {
            return false;
        }

        var data = start.Array!;
        var milliseconds = Int32(start, 0);
        var end = countAt + 1 + (data[start.Offset + countAt] * PairSize);
        if (milliseconds is < 0 or >= MillisecondsPerDay || end > start.Count)
        {
            return false;
        }

        for (var pair = countAt + 1; pair < end; pair += PairSize)
        {
            if (data[start.Offset + pair] >= valueDefinitions)
            {
                return false;
            }
        }

        return end == start.Count
            || (end + TimeSize <= start.Count && CanFollow(Int32(start, end), UInt16(start, end + 4), milliseconds, UInt16(start, 4)));
    }

    private static int Int32(ArraySegment<byte> bytes, int at) => UInt16(bytes, at) | (UInt16(bytes, at + 2) << 16);

    private static int UInt16(ArraySegment<byte> bytes, int at) => bytes.Array![bytes.Offset + at] | (bytes.Array[bytes.Offset + at + 1] << 8);
}
