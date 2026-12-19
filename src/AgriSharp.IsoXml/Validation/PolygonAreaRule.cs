using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Validation;

/// <summary>
/// Checks the rings of every polygon (ISOX3003) and the areas that partfields and polygons state (ISOX3004, ISOX3005)
/// against those of their rings on the WGS 84 ellipsoid, reading binary point files.
/// </summary>
/// <remarks>
/// <para>
/// Rings are the line strings of type <see cref="IsoLineStringType.PolygonExterior"/> (outer) and
/// <see cref="IsoLineStringType.PolygonInterior"/> (holes). A polygon's area (<see cref="IsoPolygon.Area"/>) is that of
/// its own outer rings less its holes; a partfield's (<see cref="IsoPartfield.Area"/>) that of the rings of all its
/// <see cref="IsoPolygonType.PartfieldBoundary"/> polygons, as <see cref="TaskDataSet.ReadRegionAsync"/> reads them.
/// </para>
/// <para>
/// Source (implementations; the standard says neither how an area is computed nor what a ring needs): isoxml-go and
/// sdsd require at least three different points in a ring; the exports we know state partfield and polygon areas
/// within 0.1 % of the ellipsoidal area, isoxml-dotnet's tests allow 1 %, and some writers state 0 when they do not
/// know the area. Areas are not compared for an element without rings, with a ring whose positions cannot all be read
/// (what reading finds is reported), or whose rings enclose no area.
/// </para>
/// </remarks>
internal sealed class PolygonAreaRule : ISemanticRule
{
    private const double Tolerance = 0.01;

    // A computed area below this (in square metres) counts as none, e.g. that of a polygon with only holes.
    private const double NoArea = 0.5;

    /// <summary>Whether a line string is a ring this rule reads: an outer ring or a hole of a polygon.</summary>
    public static bool IsRing(IsoLineString lineString) =>
        lineString.Parent is IsoPolygon
        && lineString.Type is IsoLineStringType.PolygonExterior or IsoLineStringType.PolygonInterior;

    public async Task CheckAsync(SemanticContext context, CancellationToken cancellationToken)
    {
        // The area of each polygon's rings, or null when it has no rings or a ring's positions cannot all be read.
        var areas = new Dictionary<IsoPolygon, double?>();
        foreach (var polygon in context.TaskData.GetDescendantElements().OfType<IsoPolygon>().ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            double? area = null;
            var complete = true;
            foreach (var lineString in polygon.LineStrings.ToList())
            {
                if (!IsRing(lineString))
                {
                    continue;
                }

                var sign = lineString.Type == IsoLineStringType.PolygonExterior ? 1 : -1;

                var (points, read) = await context.ReadPointsAsync(lineString.Points, cancellationToken).ConfigureAwait(false);
                complete &= read;
                var different = GeoMeasure.DifferentPositions(points);
                if (read && different < 3)
                {
                    context.Report(IsoXmlDiagnostics.RingTooFewPositions, lineString, ElementLocation.Describe(lineString), different);
                }

                area = (area ?? 0) + (sign * GeoMeasure.Area(points));
            }

            areas.Add(polygon, complete ? area : null);
            if (polygon.Area is { } stated && complete)
            {
                Compare(context, polygon, "C", stated, area);
            }
        }

        foreach (var partfield in context.TaskData.Partfields)
        {
            if (!partfield.HasArea)
            {
                continue;
            }

            double? area = null;
            var complete = true;
            foreach (var polygon in partfield.Polygons.Where(p => p.Type == IsoPolygonType.PartfieldBoundary))
            {
                var polygonArea = areas[polygon];
                if (polygonArea is null && polygon.LineStrings.Any(IsRing))
                {
                    complete = false;
                    break;
                }

                if (polygonArea is { } value)
                {
                    area = (area ?? 0) + value;
                }
            }

            if (complete)
            {
                Compare(context, partfield, "D", partfield.Area, area);
            }
        }
    }

    private static void Compare(SemanticContext context, IsoElement element, string attribute, uint stated, double? computed)
    {
        if (computed is not { } area || area < NoArea)
        {
            return;
        }

        var name = element.AttributeName(attribute) + ElementLocation.OfId(element);
        var rounded = Math.Round(area);
        if (stated == 0)
        {
            context.Report(IsoXmlDiagnostics.StatedAreaZero, element, name, rounded);
            return;
        }

        var difference = (stated - area) / area;
        if (Math.Abs(difference) > Tolerance)
        {
            context.Report(IsoXmlDiagnostics.StatedAreaDiffers, element, name, stated, difference * 100, rounded);
        }
    }
}
