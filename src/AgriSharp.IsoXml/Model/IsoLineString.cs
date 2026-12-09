using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A line string (<c>LSG</c>): points connected in order, e.g. the boundary ring of a polygon, a tramline or a fence.
/// </summary>
/// <remarks>
/// In version 4 a point may stand for all points of a binary point file (<see cref="IsoPoint.IsPointFile"/>). Read all
/// positions, those of point files included, with
/// <see cref="TaskDataSet.ReadPointsAsync"/>.
/// </remarks>
[IsoElement("LSG")]
public sealed partial class IsoLineString : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>What the line string is. ISO: LSG.A <c>LineStringType</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoLineStringType Type { get; set; }

    /// <summary>The name. ISO: LSG.B <c>LineStringDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>
    /// The width, 0 to 4294967294; in millimetres according to the implementations we know (the schema gives no unit).
    /// ISO: LSG.C <c>LineStringWidth</c>.
    /// </summary>
    [IsoAttr("C", Min = 0, Max = 4294967294)]
    public partial uint? Width { get; set; }

    /// <summary>
    /// The length, 0 to 4294967294; in millimetres according to the implementations we know (the schema gives no unit).
    /// It is the length the file states; compute it in metres with
    /// <see cref="Geometry.GeoMeasure.Length(System.Collections.Generic.IReadOnlyList{Geometry.PointRecord})"/>, which
    /// counts the edge back to the first point only if the line string repeats that point at its end.
    /// ISO: LSG.D <c>LineStringLength</c>.
    /// </summary>
    [IsoAttr("D", Min = 0, Max = 4294967294)]
    public partial uint? Length { get; set; }

    /// <summary>The colour, 0 to 254. ISO: LSG.E <c>LineStringColour</c>.</summary>
    /// <remarks>
    /// The schema states no meaning. isoxml-go has helpers that treat it as a colour index of the virtual terminal
    /// (ISO 11783-6); published colour tables differ for codes 232 and above. The library does not map it to a colour.
    /// </remarks>
    [IsoAttr("E", Min = 0, Max = 254)]
    public partial byte? Colour { get; set; }

    /// <summary>The ID (version 4). ISO: LSG.F <c>LineStringId</c>.</summary>
    [IsoAttr("F", Since = IsoVersion.V4)]
    public partial IsoId? Id { get; set; }

    /// <summary>
    /// The points (<c>PNT</c>) in order; the schema requires at least two in version 3 and at least one in version 4.
    /// </summary>
    [IsoChild(Min = 1, MinV3 = 2)]
    public partial IsoList<IsoPoint> Points { get; }
}

/// <summary>What a line string is (LSG.A <c>LineStringType</c>); the names are the schema's.</summary>
public enum IsoLineStringType : byte
{
    /// <summary>An outer boundary of a polygon.</summary>
    PolygonExterior = 1,

    /// <summary>An inner boundary of a polygon: a hole.</summary>
    PolygonInterior = 2,

    /// <summary>A tramline.</summary>
    TramLine = 3,

    /// <summary>A sampling route.</summary>
    SamplingRoute = 4,

    /// <summary>A guidance pattern (version 3: <c>GuidancePath</c>).</summary>
    GuidancePattern = 5,

    /// <summary>A drainage.</summary>
    Drainage = 6,

    /// <summary>A fence.</summary>
    Fence = 7,

    /// <summary>A flag.</summary>
    Flag = 8,

    /// <summary>An obstacle.</summary>
    [IsoSince(IsoVersion.V4)]
    Obstacle = 9,
}
