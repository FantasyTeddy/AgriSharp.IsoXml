using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A base station (<c>BSN</c>, version 4) and its position.</summary>
[IsoElement("BSN", Since = IsoVersion.V4)]
public sealed partial class IsoBaseStation : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: BSN.A <c>BaseStationId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: BSN.B <c>BaseStationDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>The latitude in degrees, −90 to 90. ISO: BSN.C <c>BaseStationNorth</c>.</summary>
    [IsoAttr("C", Required = true, FractionDigits = 9, Min = -90.0, Max = 90.0)]
    public partial double Latitude { get; set; }

    /// <summary>The longitude in degrees, −180 to 180. ISO: BSN.D <c>BaseStationEast</c>.</summary>
    [IsoAttr("D", Required = true, FractionDigits = 9, Min = -180.0, Max = 180.0)]
    public partial double Longitude { get; set; }

    /// <summary>
    /// The altitude, −2147483647 to 2147483647; in millimetres according to the implementations we know (the schema
    /// gives no unit). ISO: BSN.E <c>BaseStationUp</c>.
    /// </summary>
    [IsoAttr("E", Required = true, Min = -2147483647, Max = 2147483647)]
    public partial long Altitude { get; set; }
}
