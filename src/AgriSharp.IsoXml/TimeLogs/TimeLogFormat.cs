using System;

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

    private static readonly DateTime Epoch = new(1980, 1, 1);

    /// <summary>The date and time of a number of days since 1980-01-01 and milliseconds since midnight.</summary>
    public static DateTime TimeOf(int days, long milliseconds) =>
        Epoch.AddTicks((days * TimeSpan.TicksPerDay) + (milliseconds * TimeSpan.TicksPerMillisecond));
}
