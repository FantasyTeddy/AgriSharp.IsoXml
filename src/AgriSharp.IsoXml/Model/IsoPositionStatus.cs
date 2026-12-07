using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>How a position was determined (PTN.D <c>PositionStatus</c>).</summary>
/// <remarks>
/// The schema defines the values 0 to 15 and marks 9 to 13 as reserved; a binary TimeLog can hold any byte. Values
/// without a name here are kept as their number.
/// </remarks>
[IsoReservedValues(9, 10, 11, 12, 13)]
public enum IsoPositionStatus : byte
{
    /// <summary>No fix (the schema's "no GPS fix").</summary>
    NoGnssFix = 0,

    /// <summary>A GNSS fix.</summary>
    GnssFix = 1,

    /// <summary>A differential GNSS fix.</summary>
    DgnssFix = 2,

    /// <summary>A precise GNSS fix.</summary>
    PreciseGnss = 3,

    /// <summary>An RTK fixed integer solution.</summary>
    RtkFixedInteger = 4,

    /// <summary>An RTK float solution.</summary>
    RtkFloat = 5,

    /// <summary>Estimated by dead reckoning (the schema's "Est (DR) mode").</summary>
    DeadReckoning = 6,

    /// <summary>Entered manually.</summary>
    ManualInput = 7,

    /// <summary>Simulated.</summary>
    Simulated = 8,

    /// <summary>An error.</summary>
    Error = 14,

    /// <summary>Not available.</summary>
    NotAvailable = 15,
}
