using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A guidance group of a partfield (<c>GGP</c>, version 4): guidance patterns and polygons.</summary>
[IsoElement("GGP", Since = IsoVersion.V4)]
public sealed partial class IsoGuidanceGroup : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: GGP.A <c>GuidanceGroupId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: GGP.B <c>GuidanceGroupDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>The guidance patterns (<c>GPN</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoGuidancePattern> Patterns { get; }

    /// <summary>The polygons (<c>PLN</c>); the schema notes "BoundaryPolygon".</summary>
    [IsoChild]
    public partial IsoList<IsoPolygon> Polygons { get; }
}
