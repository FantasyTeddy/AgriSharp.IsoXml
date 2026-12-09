using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// Reads the area a partfield covers: the outer rings and holes of its polygons of type
    /// <see cref="IsoPolygonType.PartfieldBoundary"/>, with the points of their binary point files; e.g.
    /// <c>var region = await set.ReadRegionAsync(partfield); var area = GeoMeasure.Area(region);</c>. Read once, the
    /// region can be measured with <see cref="GeoMeasure"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The outer rings are the line strings of type <see cref="IsoLineStringType.PolygonExterior"/>, the holes those of
    /// type <see cref="IsoLineStringType.PolygonInterior"/>, of any of these polygons: a hole may lie in another polygon
    /// than the outer ring around it, as the implementations we know sometimes write it. Other polygons (e.g. obstacles
    /// or water) and other line strings are not part of the region.
    /// </para>
    /// <para>
    /// The standard does not say how a partfield's area (<see cref="IsoPartfield.Area"/>) is computed. The exports of
    /// farm management and machine software we know state that of the outer rings less that of the holes on the WGS 84
    /// ellipsoid, as <see cref="GeoMeasure.Area(GeoRegion)"/> computes it, within 0.1 %.
    /// </para>
    /// <para>
    /// Each ring is read as <see cref="ReadPointsAsync"/> reads it. A point without a readable position is left out,
    /// and a ring of fewer than three different positions is kept; each is reported in
    /// <see cref="GeoRegion.Diagnostics"/>.
    /// </para>
    /// </remarks>
    /// <param name="partfield">A partfield of the set's task data.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The region; without rings if the partfield has no such polygon.</returns>
    /// <exception cref="ArgumentException">The partfield is not part of the set's task data.</exception>
    /// <exception cref="IsoXmlFormatException">A point names a binary point file that the set lacks or that cannot be read.</exception>
    /// <exception cref="IsoXmlLimitExceededException">A file is larger than <see cref="LoadOptions.MaxSetSize"/> allows.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">A file cannot be read, as access to it is denied.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    public async Task<GeoRegion> ReadRegionAsync(IsoPartfield partfield, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(partfield);
        CheckPartOfSet(partfield, nameof(partfield));
        var exteriors = new List<PointList>();
        var interiors = new List<PointList>();
        var diagnostics = new List<Diagnostic>();
        var locate = Locator();
        foreach (var polygon in partfield.Polygons.Where(p => p.Type == IsoPolygonType.PartfieldBoundary).ToList())
        {
            foreach (var lineString in polygon.LineStrings.ToList())
            {
                var rings = lineString.Type switch
                {
                    IsoLineStringType.PolygonExterior => exteriors,
                    IsoLineStringType.PolygonInterior => interiors,
                    _ => null,
                };
                if (rings is null)
                {
                    continue;
                }

                var points = await ReadPointsCoreAsync(lineString.Points, cancellationToken, locate: locate).ConfigureAwait(false);
                diagnostics.AddRange(points.Diagnostics);
                var different = GeoMeasure.DifferentPositions(points);
                if (different < 3)
                {
                    diagnostics.Add(Diagnostic.Create(
                        IsoXmlDiagnostics.RingTooFewPositions, lineString, locate(lineString), ElementLocation.Describe(lineString), different));
                }

                rings.Add(points);
            }
        }

        return new GeoRegion(exteriors.AsReadOnly(), interiors.AsReadOnly(), diagnostics.AsReadOnly());
    }
}
