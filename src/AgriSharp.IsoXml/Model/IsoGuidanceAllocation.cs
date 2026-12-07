using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A guidance allocation of a task (<c>GAN</c>, version 4): a guidance group, with allocation stamps and shifts.</summary>
[IsoElement("GAN", Since = IsoVersion.V4)]
public sealed partial class IsoGuidanceAllocation : IsoElement
{
    /// <summary>The guidance group (<c>GGP</c>). ISO: GAN.A <c>GuidanceGroupIdRef</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoGuidanceGroup>? GuidanceGroup { get; set; }

    /// <summary>When the allocation applies (<c>ASP</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoAllocationStamp> AllocationStamps { get; }

    /// <summary>The shifts (<c>GST</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoGuidanceShift> Shifts { get; }
}
