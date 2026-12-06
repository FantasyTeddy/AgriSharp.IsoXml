using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A value presentation of a device (<c>DVP</c>): how to show a raw value to the operator, with an offset, a scale, a
/// number of decimals and a unit.
/// </summary>
/// <remarks>
/// ISO 11783-10 (Annex D.25) defines the presented value as (raw value + <see cref="Offset"/>) × <see cref="Scale"/>,
/// rounded to <see cref="NumberOfDecimals"/> decimals.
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

    /// <summary>
    /// Returns a raw value as the device presents it: (<paramref name="raw"/> + <see cref="Offset"/>) ×
    /// <see cref="Scale"/>, to show with <see cref="NumberOfDecimals"/> decimals and the unit
    /// <see cref="UnitDesignator"/> (ISO 11783-10, Annex D.25). The value is not rounded; ISO 11783-10 rounds the
    /// presented value to <see cref="NumberOfDecimals"/> decimals.
    /// </summary>
    /// <returns>
    /// The value, or <see langword="null"/> if the offset or scale is missing or invalid, or the scale is not positive
    /// (the schema requires at least 0.000000001).
    /// </returns>
    /// <remarks>
    /// The value in the dictionary's unit, which does not depend on the device, comes from
    /// <see cref="DataDictionary.DdiEntry.GetScaledValue"/>.
    /// </remarks>
    public double? GetDisplayValue(long raw) =>
        HasOffset && HasScale && Scale > 0 ? ((double)raw + Offset) * Scale : null;
}
