using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A value presentation of a device (<c>DVP</c>): how to show a raw value to the operator, with an offset, a scale, a
/// number of decimals and a unit.
/// </summary>
/// <remarks>
/// Implementations (ISOv4Plugin and isoxml-go agree) show (raw value + <see cref="Offset"/>) × <see cref="Scale"/>; this
/// library has not checked the formula against ISO 11783-10.
/// </remarks>
[IsoElement("DVP")]
public sealed partial class IsoDeviceValuePresentation : IsoElement
{
    /// <summary>The object ID within the device, 1 to 65534. ISO: DVP.A <c>DeviceValuePresentationObjectId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial ushort ObjectId { get; set; }

    /// <summary>The offset added to the raw value. ISO: DVP.B <c>Offset</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial int Offset { get; set; }

    /// <summary>The scale, 0.000000001 to 100000000. ISO: DVP.C <c>Scale</c>.</summary>
    [IsoAttr("C", Required = true, FractionDigits = IsoAttrAttribute.AnyFractionDigits)]
    public partial double Scale { get; set; }

    /// <summary>The number of decimals to show, 0 to 7. ISO: DVP.D <c>NumberOfDecimals</c>.</summary>
    [IsoAttr("D", Required = true)]
    public partial byte NumberOfDecimals { get; set; }

    /// <summary>The unit to show, e.g. <c>l/ha</c>. ISO: DVP.E <c>UnitDesignator</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? UnitDesignator { get; set; }
}
