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
public sealed partial class IsoDeviceValuePresentation : IsoElement, IIsoValuePresentation
{
    /// <summary>The object ID within the device, 1 to 65534. ISO: DVP.A <c>DeviceValuePresentationObjectId</c>.</summary>
    [IsoAttr("A", Required = true, Min = 1, Max = 65534)]
    public partial ushort ObjectId { get; set; }

    /// <summary>The offset added to the raw value. ISO: DVP.B <c>Offset</c>.</summary>
    [IsoAttr("B", Required = true, Min = -2147483648, Max = 2147483647)]
    public partial int Offset { get; set; }

    /// <summary>The scale, 0.000000001 to 100000000. ISO: DVP.C <c>Scale</c>.</summary>
    [IsoAttr("C", Required = true, FractionDigits = IsoAttrAttribute.AnyFractionDigits, Min = 0.000000001, Max = 100000000.0)]
    public partial double Scale { get; set; }

    /// <summary>The number of decimals to show, 0 to 7. ISO: DVP.D <c>NumberOfDecimals</c>.</summary>
    [IsoAttr("D", Required = true, Min = 0, Max = 7)]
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
    /// <para>
    /// The value in the dictionary's unit, which does not depend on the device, comes from
    /// <see cref="DataDictionary.DdiEntry.GetScaledValue"/>.
    /// </para>
    /// <para>
    /// In a presentation created in code, the offset and scale, like every required attribute, count as missing until
    /// they are set, although <see cref="Offset"/> reads 0: this returns <see langword="null"/> until then, and saving
    /// reports each required attribute that is missing (ISOX1005). For no offset, set <see cref="Offset"/> to 0.
    /// </para>
    /// </remarks>
    public double? GetDisplayValue(long raw) =>
        PresentedValue.Of(raw, HasOffset, Offset, HasScale, Scale);

    /// <inheritdoc/>
    public int? GetRawValue(double displayValue) =>
        PresentedValue.RawOf(displayValue, HasOffset, Offset, HasScale, Scale);
}
