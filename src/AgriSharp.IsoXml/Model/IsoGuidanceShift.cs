using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A shift of guidance (<c>GST</c>, version 4).</summary>
[IsoElement("GST", Since = IsoVersion.V4)]
public sealed partial class IsoGuidanceShift : IsoElement
{
    /// <summary>The guidance group (<c>GGP</c>). ISO: GST.A <c>GuidanceGroupIdRef</c>.</summary>
    [IsoAttr("A")]
    public partial Ref<IsoGuidanceGroup>? GuidanceGroup { get; set; }

    /// <summary>The guidance pattern (<c>GPN</c>). ISO: GST.B <c>GuidancePatternIdRef</c>.</summary>
    [IsoAttr("B")]
    public partial Ref<IsoGuidancePattern>? GuidancePattern { get; set; }

    /// <summary>The shift to the east (the schema gives no unit). ISO: GST.C <c>GuidanceEastShift</c>.</summary>
    [IsoAttr("C")]
    public partial int? EastShift { get; set; }

    /// <summary>The shift to the north (the schema gives no unit). ISO: GST.D <c>GuidanceNorthShift</c>.</summary>
    [IsoAttr("D")]
    public partial int? NorthShift { get; set; }

    /// <summary>The propagation offset (the schema gives no unit). ISO: GST.E <c>PropagationOffset</c>.</summary>
    [IsoAttr("E")]
    public partial int? PropagationOffset { get; set; }

    /// <summary>When the shift applies (<c>ASP</c>); the schema allows at most one.</summary>
    [IsoChild]
    public partial IsoList<IsoAllocationStamp> AllocationStamps { get; }
}
