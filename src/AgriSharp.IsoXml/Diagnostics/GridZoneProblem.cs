namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// Why the treatment zone of a grid is unusable: an argument of <see cref="IsoXmlDiagnostics.GridZoneUnusable"/>. The
/// English message states it in the words given here, where <c>{3}</c> is the zone code.
/// </summary>
/// <remarks>
/// <para>
/// Its values are part of that diagnostic's contract, including the argument positions their words refer to;
/// a value keeps its number.
/// </para>
/// </remarks>
public enum GridZoneProblem
{
    /// <summary>"its task has no treatment zones" (grid type 1).</summary>
    NoTreatmentZones = 0,

    /// <summary>"it names no treatment zone" (grid type 2).</summary>
    NoZoneCode = 1,

    /// <summary>"its task has no treatment zone {3}" (grid type 2).</summary>
    ZoneMissing = 2,

    /// <summary>"its treatment zone {3} has no process data variables" (grid type 2).</summary>
    ZoneWithoutVariables = 3,
}
