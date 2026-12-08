using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A variety of a crop type (<c>CVT</c>).</summary>
[IsoElement("CVT")]
public sealed partial class IsoCropVariety : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: CVT.A <c>CropVarietyId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: CVT.B <c>CropVarietyDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>The product (<c>PDT</c>, version 4). ISO: CVT.C <c>ProductIdRef</c>.</summary>
    [IsoAttr("C", Since = IsoVersion.V4)]
    public partial Ref<IsoProduct>? Product { get; set; }
}
