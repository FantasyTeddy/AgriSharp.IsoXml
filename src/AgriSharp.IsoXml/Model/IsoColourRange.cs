using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A range of values and its colour in a colour legend (<c>CRG</c>).</summary>
[IsoElement("CRG")]
public sealed partial class IsoColourRange : IsoElement
{
    /// <summary>The lowest value, −2147483647 to 2147483647. ISO: CRG.A <c>MinimumValue</c>.</summary>
    [IsoAttr("A", Required = true, Min = -2147483647, Max = 2147483647)]
    public partial int Minimum { get; set; }

    /// <summary>The highest value, −2147483647 to 2147483647. ISO: CRG.B <c>MaximumValue</c>.</summary>
    [IsoAttr("B", Required = true, Min = -2147483647, Max = 2147483647)]
    public partial int Maximum { get; set; }

    /// <summary>The colour, 0 to 254. ISO: CRG.C <c>Colour</c>.</summary>
    [IsoAttr("C", Required = true, Min = 0, Max = 254)]
    public partial byte Colour { get; set; }
}
