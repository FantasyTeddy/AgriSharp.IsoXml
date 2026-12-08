using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A coded comment (<c>CCT</c>) with its list values. A task refers to it with a comment allocation.
/// </summary>
[IsoElement("CCT")]
public sealed partial class IsoCodedComment : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: CCT.A <c>CodedCommentId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: CCT.B <c>CodedCommentDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>The scope. ISO: CCT.C <c>CodedCommentScope</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial IsoCodedCommentScope Scope { get; set; }

    /// <summary>The group (<c>CCG</c>). ISO: CCT.D <c>CodedCommentGroupIdRef</c>.</summary>
    [IsoAttr("D")]
    public partial Ref<IsoCodedCommentGroup>? Group { get; set; }

    /// <summary>The list values (<c>CCL</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoCodedCommentListValue> ListValues { get; }
}

/// <summary>The scope of an <see cref="IsoCodedComment"/> (CCT.C <c>CodedCommentScope</c>); the names are the schema's.</summary>
public enum IsoCodedCommentScope : byte
{
    /// <summary>A point.</summary>
    Point = 1,

    /// <summary>Global.</summary>
    Global = 2,

    /// <summary>Continuous.</summary>
    Continuous = 3,
}
