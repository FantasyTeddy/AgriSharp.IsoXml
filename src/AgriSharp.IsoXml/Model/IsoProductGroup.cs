using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A product group (<c>PGP</c>).</summary>
[IsoElement("PGP")]
public sealed partial class IsoProductGroup : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: PGP.A <c>ProductGroupId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: PGP.B <c>ProductGroupDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>
    /// Whether it is a product group or a crop type (version 4); <see langword="null"/> if the file does not say, for
    /// which the schema names <see cref="IsoProductGroupType.ProductGroup"/> the default. ISO: PGP.C
    /// <c>ProductGroupType</c>.
    /// </summary>
    [IsoAttr("C", Since = IsoVersion.V4)]
    public partial IsoProductGroupType? Type { get; set; }
}

/// <summary>What an <see cref="IsoProductGroup"/> is (PGP.C <c>ProductGroupType</c>, version 4); the names are the schema's.</summary>
public enum IsoProductGroupType : byte
{
    /// <summary>A product group; the schema calls it the default.</summary>
    ProductGroup = 1,

    /// <summary>A crop type.</summary>
    CropType = 2,
}
