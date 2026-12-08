using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>The capabilities of a task controller (<c>TCC</c>, version 4).</summary>
[IsoElement("TCC", Since = IsoVersion.V4)]
public sealed partial class IsoTaskControllerCapabilities : IsoElement, IIsoDesignated
{
    /// <summary>The NAME of the task controller. ISO: TCC.A <c>TaskControllerControlFunctionNAME</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoName ControlFunctionName { get; set; }

    /// <summary>The name. ISO: TCC.B <c>TaskControllerDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 153)]
    public partial string Designator { get; set; }

    /// <summary>The version of the standard the task controller follows. ISO: TCC.C <c>VersionNumber</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial IsoTaskControllerVersion VersionNumber { get; set; }

    /// <summary>The provided capabilities, 0 to 63; the schema gives no meaning (isoxml-go describes a bit field). ISO: TCC.D <c>ProvidedCapabilities</c>.</summary>
    [IsoAttr("D", Required = true, Min = 0, Max = 63)]
    public partial byte ProvidedCapabilities { get; set; }

    /// <summary>The number of booms for section control, 0 to 254. ISO: TCC.E <c>NumberOfBoomsSectionControl</c>.</summary>
    [IsoAttr("E", Required = true, Min = 0, Max = 254)]
    public partial byte NumberOfBoomsSectionControl { get; set; }

    /// <summary>
    /// The number of sections for section control, 0 to 254. ISO: TCC.F <c>NumberOfSectionsSectionControl</c>.
    /// </summary>
    [IsoAttr("F", Required = true, Min = 0, Max = 254)]
    public partial byte NumberOfSectionsSectionControl { get; set; }

    /// <summary>The number of control channels, 0 to 254. ISO: TCC.G <c>NumberOfControlChannels</c>.</summary>
    [IsoAttr("G", Required = true, Min = 0, Max = 254)]
    public partial byte NumberOfControlChannels { get; set; }
}

/// <summary>
/// The version of the standard a task controller follows (TCC.C <c>VersionNumber</c>); the names follow the schema's
/// labels, which name stages of the standard.
/// </summary>
public enum IsoTaskControllerVersion : byte
{
    /// <summary>The first draft international standard (DIS.1).</summary>
    Dis1 = 0,

    /// <summary>The final draft international standard, first edition (FDIS.1).</summary>
    Fdis1 = 1,

    /// <summary>FDIS.2 and the first edition published as an international standard.</summary>
    Fdis2 = 2,

    /// <summary>The draft international standard of the second edition (E2.DIS).</summary>
    E2Dis = 3,

    /// <summary>The final draft international standard of the second edition (E2.FDIS).</summary>
    E2Fdis = 4,
}
