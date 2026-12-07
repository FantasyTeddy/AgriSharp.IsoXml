using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A comment allocation (<c>CAN</c>) of a task: a coded comment, one of its list values and a free text, each
/// optional.
/// </summary>
[IsoElement("CAN")]
public sealed partial class IsoCommentAllocation : IsoElement
{
    /// <summary>The coded comment (<c>CCT</c>). ISO: CAN.A <c>CodedCommentIdRef</c>.</summary>
    [IsoAttr("A")]
    public partial Ref<IsoCodedComment>? CodedComment { get; set; }

    /// <summary>The chosen value of the coded comment (<c>CCL</c>). ISO: CAN.B <c>CodedCommentListValueIdRef</c>.</summary>
    [IsoAttr("B")]
    public partial Ref<IsoCodedCommentListValue>? ListValue { get; set; }

    /// <summary>The free text. ISO: CAN.C <c>FreeCommentText</c>.</summary>
    [IsoAttr("C", MaxLength = 32)]
    public partial string? FreeText { get; set; }

    /// <summary>When the comment applies (<c>ASP</c>).</summary>
    [IsoChild(Max = 1)]
    public partial IsoList<IsoAllocationStamp> AllocationStamps { get; }
}
