using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A product relation (<c>PRN</c>, version 4): a product and its quantity, in a product that is a mixture.</summary>
[IsoElement("PRN", Since = IsoVersion.V4)]
public sealed partial class IsoProductRelation : IsoElement
{
    /// <summary>The product (<c>PDT</c>). ISO: PRN.A <c>ProductIdRef</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoProduct>? Product { get; set; }

    /// <summary>The quantity, 0 to 2147483647. ISO: PRN.B <c>QuantityValue</c>.</summary>
    [IsoAttr("B", Required = true, Min = 0, Max = 2147483647)]
    public partial int QuantityValue { get; set; }
}
