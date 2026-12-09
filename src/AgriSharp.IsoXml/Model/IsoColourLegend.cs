using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A colour legend (<c>CLD</c>): colours for ranges of values.</summary>
[IsoElement("CLD")]
public sealed partial class IsoColourLegend : IsoElement, IIsoIdentifiable
{
    /// <summary>The ID. ISO: CLD.A <c>ColourLegendId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The default colour, 0 to 254. ISO: CLD.B <c>DefaultColor</c>.</summary>
    /// <remarks>
    /// The schema states no meaning. isoxml-go has helpers that treat it as a colour index of the virtual terminal
    /// (ISO 11783-6); published colour tables differ for codes 232 and above. The library does not map it to a colour.
    /// </remarks>
    [IsoAttr("B", Min = 0, Max = 254)]
    public partial byte? DefaultColour { get; set; }

    /// <summary>The ranges (<c>CRG</c>); the schema requires at least one.</summary>
    [IsoChild(Min = 1)]
    public partial IsoList<IsoColourRange> Ranges { get; }
}
