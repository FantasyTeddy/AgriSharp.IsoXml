using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A product (<c>PDT</c>), e.g. a fertiliser, a seed or a mixture to apply.</summary>
[IsoElement("PDT")]
public sealed partial class IsoProduct : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: PDT.A <c>ProductId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: PDT.B <c>ProductDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>The product group (<c>PGP</c>). ISO: PDT.C <c>ProductGroupIdRef</c>.</summary>
    [IsoAttr("C")]
    public partial Ref<IsoProductGroup>? ProductGroup { get; set; }

    /// <summary>The value presentation (<c>VPN</c>) for quantities of the product. ISO: PDT.D <c>ValuePresentationIdRef</c>.</summary>
    [IsoAttr("D")]
    public partial Ref<IsoValuePresentation>? ValuePresentation { get; set; }

    /// <summary>
    /// The DDI in which quantities of the product are stated. ISO: PDT.E <c>QuantityDDI</c> (version 3: <c>AmountDDI</c>).
    /// </summary>
    [IsoAttr("E")]
    public partial IsoDdi? QuantityDdi { get; set; }

    /// <summary>The kind of product (version 4). ISO: PDT.F <c>ProductType</c>.</summary>
    [IsoAttr("F", Since = IsoVersion.V4)]
    public partial IsoProductType? Type { get; set; }

    /// <summary>ISO: PDT.G <c>MixtureRecipeQuantity</c> (version 4), 0 to 2147483647.</summary>
    [IsoAttr("G", Since = IsoVersion.V4, Min = 0, Max = 2147483647)]
    public partial int? MixtureRecipeQuantity { get; set; }

    /// <summary>ISO: PDT.H <c>DensityMassPerVolume</c> (version 4), 0 to 2147483647.</summary>
    [IsoAttr("H", Since = IsoVersion.V4, Min = 0, Max = 2147483647)]
    public partial int? DensityMassPerVolume { get; set; }

    /// <summary>ISO: PDT.I <c>DensityMassPerCount</c> (version 4), 0 to 2147483647.</summary>
    [IsoAttr("I", Since = IsoVersion.V4, Min = 0, Max = 2147483647)]
    public partial int? DensityMassPerCount { get; set; }

    /// <summary>ISO: PDT.J <c>DensityVolumePerCount</c> (version 4), 0 to 2147483647.</summary>
    [IsoAttr("J", Since = IsoVersion.V4, Min = 0, Max = 2147483647)]
    public partial int? DensityVolumePerCount { get; set; }

    /// <summary>The products of a mixture and their quantities (<c>PRN</c>, version 4).</summary>
    [IsoChild]
    public partial IsoList<IsoProductRelation> ProductRelations { get; }
}

/// <summary>The kind of a product (PDT.F <c>ProductType</c>, version 4).</summary>
public enum IsoProductType : byte
{
    /// <summary>A single product; the schema calls it the default.</summary>
#pragma warning disable CA1720 // "Single" is the schema's name for the value.
    Single = 1,
#pragma warning restore CA1720

    /// <summary>A mixture.</summary>
    Mixture = 2,

    /// <summary>A temporary mixture.</summary>
    TemporaryMixture = 3,
}
