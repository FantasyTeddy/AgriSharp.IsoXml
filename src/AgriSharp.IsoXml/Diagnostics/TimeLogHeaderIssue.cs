namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// Why a value of a TimeLog header is ignored: an argument of <see cref="IsoXmlDiagnostics.TimeLogHeaderValueIgnored"/>.
/// The English message states it in the words given here.
/// </summary>
/// <remarks>
/// <para>
/// Its values are part of that diagnostic's contract, including the argument positions their words refer to;
/// a value keeps its number.
/// </para>
/// </remarks>
public enum TimeLogHeaderIssue
{
    /// <summary>"every record holds its own time": a start time in the header (TIM.A).</summary>
    TimeStated = 0,

    /// <summary>"only the first PTN is used, as in other implementations": a second position.</summary>
    SecondPosition = 1,

    /// <summary>"the standard defines no such position field": a PTN attribute the standard does not define.</summary>
    UnknownPositionField = 2,

    /// <summary>"it is not a valid value": a fixed position value that cannot be read.</summary>
    InvalidPositionValue = 3,

    /// <summary>"the records hold the values": a fixed value of a DLV (DLV.B).</summary>
    FixedValue = 4,

    /// <summary>"they are never used, as a record can refer to the first {3} values only": {3} the number of values.</summary>
    BeyondMaximumValues = 5,
}
