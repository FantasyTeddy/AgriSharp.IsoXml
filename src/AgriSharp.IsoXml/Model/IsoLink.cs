using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A link that gives an element of the task data a further identifier (<c>LNK</c>, version 4), in
/// <see cref="IsoLinkGroup"/>.
/// </summary>
[IsoElement("LNK", Since = IsoVersion.V4)]
public sealed partial class IsoLink : IsoElement, IIsoDesignated
{
    /// <summary>
    /// The linked element, in <c>TASKDATA.XML</c> or an external file. It may be any element type of the task data that
    /// has an ID attribute (the schema lists them: BSN, CCG, CCL, CCT, CLD, CPC, CTP, CTR, CVT, DET, DVC, FRM, GGP, GPN,
    /// LSG, OTQ, PDT, PFD, PGP, PLN, PNT, TSK, VPN, WKR); the setter throws for others. A link read from a file to
    /// another type is reported, is <see langword="null"/> here, and is saved as written. ISO: LNK.A <c>ObjectIdRef</c>.
    /// </summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoElement>? Element { get; set; }

    /// <summary>The identifier, e.g. a UUID; its kind is the group's <see cref="IsoLinkGroup.Type"/>. ISO: LNK.B <c>LinkValue</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 255)]
    public partial string Value { get; set; }

    /// <summary>The name. ISO: LNK.C <c>LinkDesignator</c>.</summary>
    [IsoAttr("C", MaxLength = 32)]
    public partial string? Designator { get; set; }
}
