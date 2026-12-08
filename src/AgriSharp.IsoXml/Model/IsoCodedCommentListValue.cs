using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A value that can be chosen with a coded comment (<c>CCL</c>).</summary>
[IsoElement("CCL")]
public sealed partial class IsoCodedCommentListValue : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: CCL.A <c>CodedCommentListValueId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: CCL.B <c>CodedCommentListValueDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }
}
