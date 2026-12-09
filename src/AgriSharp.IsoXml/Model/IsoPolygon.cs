using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A polygon (<c>PLN</c>) of a partfield or a treatment zone: an area bounded by line strings.
/// </summary>
/// <remarks>
/// The implementations we know take the line strings of type <see cref="IsoLineStringType.PolygonExterior"/> as its
/// outer boundaries and those of type <see cref="IsoLineStringType.PolygonInterior"/> as holes.
/// </remarks>
[IsoElement("PLN")]
public sealed partial class IsoPolygon : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>What the polygon is. ISO: PLN.A <c>PolygonType</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoPolygonType Type { get; set; }

    /// <summary>The name. ISO: PLN.B <c>PolygonDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>
    /// The area, 0 to 4294967294; in square metres according to the implementations we know (the schema gives no unit).
    /// It is the area the file states, which the implementations we know take as that of the outer rings less that of
    /// the holes; compute it with <see cref="Geometry.GeoMeasure.Area(System.Collections.Generic.IReadOnlyList{Geometry.PointRecord})"/>
    /// for each ring, or for the polygons of a partfield's boundary with <see cref="TaskDataSet.ReadRegionAsync"/>.
    /// <see cref="TaskDataSet.ValidateAsync"/> compares the two. ISO: PLN.C <c>PolygonArea</c>.
    /// </summary>
    [IsoAttr("C", Min = 0, Max = 4294967294)]
    public partial uint? Area { get; set; }

    /// <summary>The colour, 0 to 254. ISO: PLN.D <c>PolygonColour</c>.</summary>
    /// <remarks>
    /// The schema states no meaning. isoxml-go has helpers that treat it as a colour index of the virtual terminal
    /// (ISO 11783-6); published colour tables differ for codes 232 and above. The library does not map it to a colour.
    /// </remarks>
    [IsoAttr("D", Min = 0, Max = 254)]
    public partial byte? Colour { get; set; }

    /// <summary>The ID (version 4). ISO: PLN.E <c>PolygonId</c>.</summary>
    [IsoAttr("E", Since = IsoVersion.V4)]
    public partial IsoId? Id { get; set; }

    /// <summary>The line strings (<c>LSG</c>) that bound the polygon; the schema requires at least one.</summary>
    [IsoChild(Min = 1)]
    public partial IsoList<IsoLineString> LineStrings { get; }
}

/// <summary>What a polygon is (PLN.A <c>PolygonType</c>); the names are the schema's.</summary>
public enum IsoPolygonType : byte
{
    /// <summary>The boundary of the partfield (<c>Partfield Boundary</c>).</summary>
    PartfieldBoundary = 1,

    /// <summary>A treatment zone.</summary>
    TreatmentZone = 2,

    /// <summary>A water surface.</summary>
    WaterSurface = 3,

    /// <summary>A building.</summary>
    Building = 4,

    /// <summary>A road.</summary>
    Road = 5,

    /// <summary>An obstacle.</summary>
    Obstacle = 6,

    /// <summary>A flag.</summary>
    Flag = 7,

    /// <summary>Something else.</summary>
    Other = 8,

    /// <summary>The main field.</summary>
    [IsoSince(IsoVersion.V4)]
    Mainfield = 9,

    /// <summary>A headland.</summary>
    [IsoSince(IsoVersion.V4)]
    Headland = 10,

    /// <summary>A buffer zone.</summary>
    [IsoSince(IsoVersion.V4)]
    BufferZone = 11,

    /// <summary>A windbreak.</summary>
    [IsoSince(IsoVersion.V4)]
    Windbreak = 12,
}
