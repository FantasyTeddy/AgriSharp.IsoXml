using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A value presentation of the task data (<c>VPN</c>): how to show a raw value, such as the rate of a process data
/// variable or the quantity of a product, with an offset, a scale, a number of decimals and a unit.
/// </summary>
/// <remarks>
/// It has the attributes of a device's value presentation (<see cref="IsoDeviceValuePresentation"/>), for which
/// ISO 11783-10 (Annex D.25) states the formula.
/// </remarks>
[IsoElement("VPN")]
public sealed partial class IsoValuePresentation : IsoElement, IIsoIdentifiable, IIsoValuePresentation
{
    /// <summary>The ID. ISO: VPN.A <c>ValuePresentationId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The offset added to the raw value. ISO: VPN.B <c>Offset</c>.</summary>
    [IsoAttr("B", Required = true, Min = -2147483648, Max = 2147483647)]
    public partial int Offset { get; set; }

    /// <summary>The scale, 0.000000001 to 100000000. ISO: VPN.C <c>Scale</c>.</summary>
    [IsoAttr("C", Required = true, FractionDigits = IsoAttrAttribute.AnyFractionDigits, Min = 0.000000001, Max = 100000000.0)]
    public partial double Scale { get; set; }

    /// <summary>The number of decimals to show, 0 to 7. ISO: VPN.D <c>NumberOfDecimals</c>.</summary>
    [IsoAttr("D", Required = true, Min = 0, Max = 7)]
    public partial byte NumberOfDecimals { get; set; }

    /// <summary>The unit to show, e.g. <c>l/ha</c>. ISO: VPN.E <c>UnitDesignator</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? UnitDesignator { get; set; }

    /// <summary>The colour legend (<c>CLD</c>). ISO: VPN.F <c>ColourLegendIdRef</c>.</summary>
    [IsoAttr("F")]
    public partial Ref<IsoColourLegend>? ColourLegend { get; set; }

    /// <summary>
    /// Returns a raw value as it is presented: (<paramref name="raw"/> + <see cref="Offset"/>) × <see cref="Scale"/>;
    /// round it to <see cref="NumberOfDecimals"/> decimals when showing it, with the unit <see cref="UnitDesignator"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ISO 11783-10 states this formula, and the rounding, for the device's value presentation (Annex D.25); for this
    /// element the formula comes from an implementation (the Java ISOXML parser of the SDSD project applies it to
    /// grid values). The value returned is not rounded.
    /// </para>
    /// <para>
    /// In a presentation created in code, the offset and scale, like every required attribute, count as missing until
    /// they are set, although <see cref="Offset"/> reads 0: this returns <see langword="null"/> until then, and saving
    /// reports each required attribute that is missing (ISOX1005). For no offset, set <see cref="Offset"/> to 0.
    /// </para>
    /// </remarks>
    /// <returns>
    /// The value, or <see langword="null"/> if the offset or scale is missing or invalid, or the scale is not positive
    /// (the schema requires at least 0.000000001).
    /// </returns>
    public double? GetDisplayValue(long raw) =>
        PresentedValue.Of(raw, HasOffset, Offset, HasScale, Scale);

    /// <inheritdoc/>
    public int? GetRawValue(double displayValue) =>
        PresentedValue.RawOf(displayValue, HasOffset, Offset, HasScale, Scale);
}
