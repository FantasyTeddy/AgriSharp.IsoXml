using System;
using System.Collections.Generic;
using System.Globalization;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>The position fields of a TimeLog record (the attributes of the header's <c>PTN</c>).</summary>
[Flags]
public enum TimeLogPositionFields
{
    /// <summary>No field.</summary>
    None = 0,

    /// <summary>The latitude (PTN.A <c>PositionNorth</c>).</summary>
    North = 1 << 0,

    /// <summary>The longitude (PTN.B <c>PositionEast</c>).</summary>
    East = 1 << 1,

    /// <summary>The altitude (PTN.C <c>PositionUp</c>).</summary>
    Up = 1 << 2,

    /// <summary>How the position was determined (PTN.D <c>PositionStatus</c>).</summary>
    Status = 1 << 3,

    /// <summary>The position dilution of precision (PTN.E <c>PDOP</c>).</summary>
    Pdop = 1 << 4,

    /// <summary>The horizontal dilution of precision (PTN.F <c>HDOP</c>).</summary>
    Hdop = 1 << 5,

    /// <summary>The number of satellites (PTN.G <c>NumberOfSatellites</c>).</summary>
    Satellites = 1 << 6,

    /// <summary>The GPS time of day in UTC (PTN.H <c>GpsUtcTime</c>).</summary>
    GpsUtcTime = 1 << 7,

    /// <summary>The GPS date (PTN.I <c>GpsUtcDate</c>).</summary>
    GpsUtcDate = 1 << 8,
}

/// <summary>
/// The header of a TimeLog (<c>TLGnnnnn.XML</c>): which position fields and which values its records hold.
/// </summary>
public sealed class TimeLogHeader
{
    internal TimeLogHeader(
        TimeLogPositionFields loggedPositionFields,
        TimeLogPositionFields fixedPositionFields,
        FixedPositionValues fixedPosition,
        IReadOnlyList<TimeLogValueDefinition> values)
    {
        LoggedPositionFields = loggedPositionFields;
        FixedPositionFields = fixedPositionFields;
        FixedPosition = fixedPosition;
        ValueDefinitions = values;
    }

    /// <summary>The position fields each record holds.</summary>
    public TimeLogPositionFields LoggedPositionFields { get; }

    /// <summary>The position fields the header gives one value for, which applies to every record.</summary>
    public TimeLogPositionFields FixedPositionFields { get; }

    /// <summary>
    /// The values a record can hold (the header's <c>DLV</c> elements), in header order; a record refers to them by
    /// their index.
    /// </summary>
    public IReadOnlyList<TimeLogValueDefinition> ValueDefinitions { get; }

    internal FixedPositionValues FixedPosition { get; }
}

/// <summary>A value that records of a TimeLog can hold: a data log value (<c>DLV</c>) of the header.</summary>
public sealed class TimeLogValueDefinition
{
    internal TimeLogValueDefinition(int index, IsoDdi? ddi, IsoId? deviceElementId, uint? pgn, byte? pgnStartBit, byte? pgnStopBit)
    {
        Index = index;
        Ddi = ddi;
        DeviceElementId = deviceElementId;
        Pgn = pgn;
        PgnStartBit = pgnStartBit;
        PgnStopBit = pgnStopBit;
    }

    /// <summary>The index by which records refer to the value: its position among the header's DLV elements.</summary>
    public int Index { get; }

    /// <summary>
    /// The data dictionary identifier (DDI) of the value, or <see langword="null"/> if the header's is not valid.
    /// ISO: DLV.A <c>ProcessDataDDI</c>.
    /// </summary>
    public IsoDdi? Ddi { get; }

    /// <summary>
    /// The ID of the device element that logged the value, e.g. <c>DET1</c>, or <see langword="null"/> if the
    /// header's is not valid. ISO: DLV.C <c>DeviceElementIdRef</c>.
    /// </summary>
    public IsoId? DeviceElementId { get; }

    /// <summary>The parameter group number of a value logged from a PGN, if any. ISO: DLV.D <c>DataLogPGN</c>.</summary>
    public uint? Pgn { get; }

    /// <summary>The first bit of the value in the PGN, if any. ISO: DLV.E <c>DataLogPGNStartBit</c>.</summary>
    public byte? PgnStartBit { get; }

    /// <summary>The last bit of the value in the PGN, if any. ISO: DLV.F <c>DataLogPGNStopBit</c>.</summary>
    public byte? PgnStopBit { get; }

    /// <inheritdoc/>
    public override string ToString() =>
        "DLV " + Index.ToString(CultureInfo.InvariantCulture) + ": DDI "
        + (Ddi is { } ddi ? ddi.ToString() : "?")
        + " (" + (DeviceElementId?.ToString() ?? "?") + ")";
}

/// <summary>The position values a header fixes for every record.</summary>
internal readonly record struct FixedPositionValues(
    double North,
    double East,
    int Up,
    byte Status,
    double Pdop,
    double Hdop,
    byte Satellites,
    uint GpsUtcTime,
    ushort GpsUtcDate);
