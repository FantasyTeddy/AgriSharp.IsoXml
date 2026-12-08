using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A partfield (<c>PFD</c>), as its name says a field or a part of one, with its shape made of polygons, line strings
/// and points.
/// </summary>
/// <remarks>
/// Read the positions of its own points, including those of binary point files, with
/// <see cref="TaskDataSet.ReadPointsAsync"/>: <c>set.ReadPointsAsync(partfield.Points)</c>. Read the area it covers, to
/// measure it, with <see cref="TaskDataSet.ReadRegionAsync"/>.
/// </remarks>
[IsoElement("PFD")]
public sealed partial class IsoPartfield : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: PFD.A <c>PartfieldId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>A code of the partfield. ISO: PFD.B <c>PartfieldCode</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Code { get; set; }

    /// <summary>The name. ISO: PFD.C <c>PartfieldDesignator</c>.</summary>
    [IsoAttr("C", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>
    /// The area, 0 to 4294967294; in square metres according to the implementations we know (the schema gives no unit).
    /// It is the area the file states; compute it with <see cref="TaskDataSet.ReadRegionAsync"/> and
    /// <see cref="Geometry.GeoMeasure.Area(Geometry.GeoRegion)"/>; <see cref="TaskDataSet.ValidateAsync"/> compares the
    /// two. ISO: PFD.D <c>PartfieldArea</c>.
    /// </summary>
    [IsoAttr("D", Required = true, Min = 0, Max = 4294967294)]
    public partial uint Area { get; set; }

    /// <summary>The customer. ISO: PFD.E <c>CustomerIdRef</c>.</summary>
    [IsoAttr("E")]
    public partial Ref<IsoCustomer>? Customer { get; set; }

    /// <summary>The farm. ISO: PFD.F <c>FarmIdRef</c>.</summary>
    [IsoAttr("F")]
    public partial Ref<IsoFarm>? Farm { get; set; }

    /// <summary>The crop type (<c>CTP</c>). ISO: PFD.G <c>CropTypeIdRef</c>.</summary>
    [IsoAttr("G")]
    public partial Ref<IsoCropType>? CropType { get; set; }

    /// <summary>The crop variety (<c>CVT</c>). ISO: PFD.H <c>CropVarietyIdRef</c>.</summary>
    [IsoAttr("H")]
    public partial Ref<IsoCropVariety>? CropVariety { get; set; }

    /// <summary>
    /// A field, itself a partfield; by the name, the field this partfield is part of. ISO: PFD.I <c>FieldIdRef</c>.
    /// </summary>
    [IsoAttr("I")]
    public partial Ref<IsoPartfield>? Field { get; set; }

    /// <summary>The polygons (<c>PLN</c>), e.g. the boundary, obstacles or water.</summary>
    [IsoChild]
    public partial IsoList<IsoPolygon> Polygons { get; }

    /// <summary>The line strings (<c>LSG</c>) that are not part of a polygon, e.g. tramlines or a fence.</summary>
    [IsoChild]
    public partial IsoList<IsoLineString> LineStrings { get; }

    /// <summary>
    /// The points (<c>PNT</c>), e.g. flags or the field access. In version 4 one of them may stand for all points of a
    /// binary point file (<see cref="IsoPoint.IsPointFile"/>).
    /// </summary>
    [IsoChild]
    public partial IsoList<IsoPoint> Points { get; }

    /// <summary>The guidance groups (<c>GGP</c>, version 4).</summary>
    [IsoChild]
    public partial IsoList<IsoGuidanceGroup> GuidanceGroups { get; }
}
