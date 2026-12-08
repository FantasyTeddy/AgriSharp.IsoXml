using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A group of coded comments (<c>CCG</c>).</summary>
[IsoElement("CCG")]
public sealed partial class IsoCodedCommentGroup : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: CCG.A <c>CodedCommentGroupId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: CCG.B <c>CodedCommentGroupDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }
}
