using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A control assignment of a task (<c>CAT</c>, version 4) between a device element of a source and one of a user, for
/// a process data DDI.
/// </summary>
[IsoElement("CAT", Since = IsoVersion.V4)]
public sealed partial class IsoControlAssignment : IsoElement
{
    /// <summary>The NAME of the source. ISO: CAT.A <c>SourceClientNAME</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoName SourceClientName { get; set; }

    /// <summary>The NAME of the user. ISO: CAT.B <c>UserClientNAME</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial IsoName UserClientName { get; set; }

    /// <summary>The structure label of the source's device. ISO: CAT.C <c>SourceDeviceStructureLabel</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial IsoStructureLabel SourceDeviceStructureLabel { get; set; }

    /// <summary>The structure label of the user's device. ISO: CAT.D <c>UserDeviceStructureLabel</c>.</summary>
    [IsoAttr("D", Required = true)]
    public partial IsoStructureLabel UserDeviceStructureLabel { get; set; }

    /// <summary>The number of the source's device element, 0 to 4095. ISO: CAT.E <c>SourceDeviceElementNumber</c>.</summary>
    [IsoAttr("E", Required = true, Min = 0, Max = 4095)]
    public partial ushort SourceDeviceElementNumber { get; set; }

    /// <summary>The number of the user's device element, 0 to 4095. ISO: CAT.F <c>UserDeviceElementNumber</c>.</summary>
    [IsoAttr("F", Required = true, Min = 0, Max = 4095)]
    public partial ushort UserDeviceElementNumber { get; set; }

    /// <summary>The DDI of the process data. ISO: CAT.G <c>ProcessDataDDI</c>.</summary>
    [IsoAttr("G", Required = true)]
    public partial IsoDdi Ddi { get; set; }

    /// <summary>When the assignment applies (<c>ASP</c>); the schema allows at most one.</summary>
    [IsoChild(Max = 1)]
    public partial IsoList<IsoAllocationStamp> AllocationStamps { get; }
}
