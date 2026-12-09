using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A treatment zone of a task (<c>TZN</c>): the values to apply in one part of the field, e.g. one rate, identified
/// within the task by its code.
/// </summary>
/// <remarks>
/// A zone applies where the task says: as the default, when the position is lost or outside the field (the task's
/// attributes <c>DefaultTreatmentZoneCode</c>, <c>PositionLostTreatmentZoneCode</c> and
/// <c>OutOfFieldTreatmentZoneCode</c>; their meaning is read from the schema's names), in the cells of a grid of
/// type 1 that hold its code, or, for a grid of type 2, as the template that says what the cells' values are (see
/// <see cref="Grids.GridCells"/>), or inside its polygon.
/// </remarks>
[IsoElement("TZN")]
public sealed partial class IsoTreatmentZone : IsoElement, IIsoDesignated
{
    /// <summary>The code, 0 to 254, by which the task and its grid refer to the zone. ISO: TZN.A <c>TreatmentZoneCode</c>.</summary>
    [IsoAttr("A", Required = true, Min = 0, Max = 254)]
    public partial byte Code { get; set; }

    /// <summary>The name. ISO: TZN.B <c>TreatmentZoneDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>The colour, 0 to 254. ISO: TZN.C <c>TreatmentZoneColour</c>.</summary>
    /// <remarks>
    /// The schema states no meaning. isoxml-go has helpers that treat it as a colour index of the virtual terminal
    /// (ISO 11783-6); published colour tables differ for codes 232 and above. The library does not map it to a colour.
    /// </remarks>
    [IsoAttr("C", Min = 0, Max = 254)]
    public partial byte? Colour { get; set; }

    /// <summary>The polygons (<c>PLN</c>) where the zone applies; the schema notes "Polygon, TreatmentZone only".</summary>
    [IsoChild]
    public partial IsoList<IsoPolygon> Polygons { get; }

    /// <summary>The process data variables (<c>PDV</c>): the values to apply.</summary>
    [IsoChild]
    public partial IsoList<IsoProcessDataVariable> ProcessDataVariables { get; }
}
