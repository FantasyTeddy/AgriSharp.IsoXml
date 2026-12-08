using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A crop type (<c>CTP</c>), e.g. wheat, with its varieties.</summary>
[IsoElement("CTP")]
public sealed partial class IsoCropType : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: CTP.A <c>CropTypeId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: CTP.B <c>CropTypeDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>The product group (<c>PGP</c>, version 4). ISO: CTP.C <c>ProductGroupIdRef</c>.</summary>
    [IsoAttr("C", Since = IsoVersion.V4)]
    public partial Ref<IsoProductGroup>? ProductGroup { get; set; }

    /// <summary>The varieties (<c>CVT</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoCropVariety> Varieties { get; }
}
