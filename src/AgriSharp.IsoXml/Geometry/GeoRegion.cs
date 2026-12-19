using System;
using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Geometry;

/// <summary>
/// An area of the earth as read from the task data: outer rings and holes, with what was found while reading them. Read
/// with <see cref="TaskDataSet.ReadRegionAsync"/> and measured with <see cref="GeoMeasure"/>; e.g.
/// <c>var region = await set.ReadRegionAsync(partfield); var area = GeoMeasure.Area(region);</c>.
/// </summary>
/// <remarks>
/// A ring keeps the points that could be read: a point without a readable position is left out, and a ring of fewer
/// than three different positions is kept, though it has no area; each is reported in
/// <see cref="Diagnostics"/>. Each ring leads back to its points with <see cref="PointList.SourceOf"/>.
/// </remarks>
public sealed class GeoRegion
{
    internal GeoRegion(IReadOnlyList<PointList> exteriors, IReadOnlyList<PointList> interiors, IReadOnlyList<Diagnostic> diagnostics)
    {
        Exteriors = exteriors;
        Interiors = interiors;
        Diagnostics = diagnostics;
    }

    /// <summary>
    /// The outer rings (line strings of type <see cref="IsoLineStringType.PolygonExterior"/>), in the order of the
    /// task data.
    /// </summary>
    public IReadOnlyList<PointList> Exteriors { get; }

    /// <summary>
    /// The holes (line strings of type <see cref="IsoLineStringType.PolygonInterior"/>), in the order of the task data.
    /// </summary>
    public IReadOnlyList<PointList> Interiors { get; }

    /// <summary>
    /// What was found while reading the rings: points left out (see <see cref="PointList.Diagnostics"/>) and rings of
    /// fewer than three different positions (<see cref="IsoXmlDiagnostics.RingTooFewPositions"/>).
    /// </summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    /// <summary>
    /// Returns the box around the outer rings: their southernmost, westernmost, northernmost and easternmost positions;
    /// e.g. the area to lay a grid over (<see cref="Model.IsoGrid.SetLayout(GeoBounds, double)"/>). Holes are not
    /// counted: they belong inside the outer rings.
    /// </summary>
    /// <remarks>
    /// The box runs from the smallest to the largest longitude, so that of a region across the 180th meridian spans the
    /// other way round the earth, and <see cref="Model.IsoGrid.SetLayout(GeoBounds, double)"/> refuses it.
    /// </remarks>
    /// <returns>The box, or <see langword="null"/> if the region has no outer ring with a position.</returns>
    public GeoBounds? GetBounds()
    {
        double south = double.PositiveInfinity, west = double.PositiveInfinity;
        double north = double.NegativeInfinity, east = double.NegativeInfinity;
        foreach (var ring in Exteriors)
        {
            foreach (var point in ring)
            {
                south = Math.Min(south, point.Latitude);
                north = Math.Max(north, point.Latitude);
                west = Math.Min(west, point.Longitude);
                east = Math.Max(east, point.Longitude);
            }
        }

        return south <= north ? new GeoBounds(south, west, north, east) : null;
    }
}
