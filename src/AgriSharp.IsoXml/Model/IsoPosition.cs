using System;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A position (<c>PTN</c>), as a GNSS receiver gives it, e.g. at the start or stop of a time.</summary>
[IsoElement("PTN")]
public sealed partial class IsoPosition : IsoElement
{
    /// <summary>The latitude in degrees, −90 to 90. ISO: PTN.A <c>PositionNorth</c>.</summary>
    [IsoAttr("A", Required = true, FractionDigits = 9, Min = -90.0, Max = 90.0)]
    public partial double Latitude { get; set; }

    /// <summary>The longitude in degrees, −180 to 180. ISO: PTN.B <c>PositionEast</c>.</summary>
    [IsoAttr("B", Required = true, FractionDigits = 9, Min = -180.0, Max = 180.0)]
    public partial double Longitude { get; set; }

    /// <summary>
    /// The altitude, −2147483648 to 2147483647; in millimetres according to the implementations we know (the schema
    /// gives no unit). ISO: PTN.C <c>PositionUp</c>.
    /// </summary>
    [IsoAttr("C", Min = -2147483648, Max = 2147483647)]
    public partial long? Altitude { get; set; }

    /// <summary>How the position was determined. ISO: PTN.D <c>PositionStatus</c>.</summary>
    [IsoAttr("D", Required = true)]
    public partial IsoPositionStatus PositionStatus { get; set; }

    /// <summary>The position dilution of precision, 0 to 99.9. ISO: PTN.E <c>PDOP</c>.</summary>
    [IsoAttr("E", FractionDigits = IsoAttrAttribute.AnyFractionDigits, Min = 0.0, Max = 99.9)]
    public partial double? Pdop { get; set; }

    /// <summary>The horizontal dilution of precision, 0 to 99.9. ISO: PTN.F <c>HDOP</c>.</summary>
    [IsoAttr("F", FractionDigits = IsoAttrAttribute.AnyFractionDigits, Min = 0.0, Max = 99.9)]
    public partial double? Hdop { get; set; }

    /// <summary>The number of satellites, 0 to 254. ISO: PTN.G <c>NumberOfSatellites</c>.</summary>
    [IsoAttr("G", Min = 0, Max = 254)]
    public partial byte? Satellites { get; set; }

    /// <summary>
    /// The GPS time since midnight UTC; the file holds whole milliseconds (the unit according to the implementations we
    /// know), from 0 to 4294967294. ISO: PTN.H <c>GpsUtcTime</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value is negative or not a whole number of milliseconds.</exception>
    [IsoAttr("H", TimeUnit = IsoTimeUnit.Milliseconds, Min = 0, Max = 4294967294)]
    public partial TimeSpan? GpsUtcTime { get; set; }

    /// <summary>
    /// The GPS date, a date without time of day with <see cref="DateTimeKind.Utc"/>; the file holds days since
    /// 1980-01-01 (the unit according to the implementations we know), from 0 to 65534. ISO: PTN.I <c>GpsUtcDate</c>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The value is not UTC, has a time of day, or lies before 1980-01-01 or more than 65535 days after it.
    /// </exception>
    [IsoAttr("I", TimeUnit = IsoTimeUnit.DaysSince1980, Min = 0, Max = 65534)]
    public partial DateTime? GpsUtcDate { get; set; }
}
