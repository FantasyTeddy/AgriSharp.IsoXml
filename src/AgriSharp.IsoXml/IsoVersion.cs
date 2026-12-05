namespace AgriSharp.IsoXml;

/// <summary>
/// A major version of the ISOXML format (ISO 11783-10). The numeric value equals the
/// <c>VersionMajor</c> attribute of <c>ISO11783_TaskData</c>.
/// </summary>
public enum IsoVersion
{
    /// <summary>ISOXML version 3.</summary>
    V3 = 3,

    /// <summary>ISOXML version 4.</summary>
    V4 = 4,
}
