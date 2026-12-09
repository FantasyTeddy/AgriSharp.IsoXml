using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>The examples of geometry.md, run on a partfield with a hole written in another polygon than its outer ring.</summary>
public sealed class GeometryPageTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    // A large field with a hole, an island in that hole with a hole of its own, a small field, a hole outside every field
    // and a "ring" of two positions; the holes are written in another boundary polygon than their outer rings, and the
    // large field comes before the island. A tram line in the boundary polygon, an obstacle, a tram line, a flag and a
    // guidance group with a boundary polygon and a pattern with one besides.
    private static readonly string Partfield =
        """<PFD A="PFD1" C="Field" D="1">"""
        + """<PLN A="1">""" + Ring(1, 47.50, 8.50, 47.52, 8.52) + Ring(1, 47.60, 8.60, 47.61, 8.61) + Ring(1, 47.5052, 8.5052, 47.5058, 8.5058)
        + """<LSG A="3"><PNT A="2" C="47.501" D="8.501"/><PNT A="2" C="47.519" D="8.501"/></LSG></PLN>"""
        + """<PLN A="1">""" + Ring(2, 47.505, 8.505, 47.506, 8.506) + Ring(2, 47.70, 8.70, 47.701, 8.701)
        + """<LSG A="2"><PNT A="2" C="47.51" D="8.51"/><PNT A="2" C="47.511" D="8.511"/></LSG>"""
        + Ring(2, 47.5054, 8.5054, 47.5056, 8.5056) + "</PLN>"
        + """<PLN A="6">""" + Ring(1, 47.51, 8.51, 47.5101, 8.5101) + "</PLN>"
        + """<LSG A="3"><PNT A="2" C="47.50" D="8.50"/><PNT A="2" C="47.52" D="8.50"/></LSG>"""
        + """<PNT A="8" C="47.515" D="8.515"/>"""
        + """<GGP A="GGP1"><GPN A="GPN1" C="1"><LSG A="5"><PNT A="2" C="47.502" D="8.502"/><PNT A="2" C="47.518" D="8.502"/></LSG>"""
        + """<PLN A="8">""" + Ring(1, 47.501, 8.501, 47.519, 8.503) + "</PLN></GPN>"
        + """<PLN A="8">""" + Ring(1, 47.50, 8.50, 47.52, 8.52) + "</PLN></GGP>"
        + "</PFD>";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_hole_is_matched_to_the_outer_ring_it_lies_in()
    {
        var set = await LoadAsync();
        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);

        // As geometry.md shows it.
        var holesOf = region.Exteriors.ToDictionary(ring => ring, _ => new List<PointList>());
        var outside = new List<PointList>();   // holes that lie in no outer ring
        foreach (var hole in region.Interiors.Where(h => GeoMeasure.Area(h) > 0))
        {
            var outer = region.Exteriors   // the smallest ring around it, e.g. an island in a hole
                .Where(ring => GeoMeasure.Area(ring) > 0 && Contains(ring, hole[0]))
                .OrderBy(ring => GeoMeasure.Area(ring))
                .FirstOrDefault();
            if (outer is null)
            {
                outside.Add(hole);
            }
            else
            {
                holesOf[outer].Add(hole);
            }
        }

        // Whether a position lies in a ring: a line from it to the east crosses the ring's edges an odd number of times.
        static bool Contains(PointList ring, PointRecord position)
        {
            var inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var (a, b) = (ring[i], ring[j]);
                if ((a.Latitude > position.Latitude) != (b.Latitude > position.Latitude)
                    && position.Longitude < a.Longitude
                        + ((position.Latitude - a.Latitude) * (b.Longitude - a.Longitude) / (b.Latitude - a.Latitude)))
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        Assert.Equal(3, region.Exteriors.Count);
        Assert.Equal(4, region.Interiors.Count);
        Assert.Same(region.Interiors[0], Assert.Single(holesOf[region.Exteriors[0]]));
        Assert.Empty(holesOf[region.Exteriors[1]]);
        Assert.Same(region.Interiors[3], Assert.Single(holesOf[region.Exteriors[2]]));
        Assert.Same(region.Interiors[1], Assert.Single(outside));

        // Area subtracts every hole, also the one outside every outer ring.
        var expected = region.Exteriors.Sum(GeoMeasure.Area) - region.Interiors.Sum(GeoMeasure.Area);
        Assert.Equal(expected, GeoMeasure.Area(region), 1e-6);
    }

    [Fact]
    public async Task A_ring_of_too_few_positions_has_no_area_and_is_reported()
    {
        var set = await LoadAsync();
        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);
        var line = region.Interiors[2];

        Assert.Equal(2, line.Count);
        Assert.Equal(0, GeoMeasure.Area(line));
        Assert.Contains(region.Diagnostics, d => d.Code == "ISOX3003");
        Assert.Same(set.TaskData.Partfields[0].Polygons[1].LineStrings[2].Points[0], line.SourceOf(0));
    }

    [Fact]
    public async Task The_other_geometry_of_a_partfield_is_read_with_ReadPointsAsync()
    {
        var set = await LoadAsync();
        var partfield = set.TaskData.Partfields[0];
        var rings = new List<PointList>();

        // As geometry.md shows it.
        foreach (var polygon in partfield.Polygons)
        {
            var boundary = polygon.Type == IsoPolygonType.PartfieldBoundary;
            foreach (var lineString in polygon.LineStrings.Where(l => !boundary
                || l.Type is not (IsoLineStringType.PolygonExterior or IsoLineStringType.PolygonInterior)))
            {
                var points = await set.ReadPointsAsync(lineString.Points, Ct);   // e.g. the ring of an obstacle
                rings.Add(points);
            }
        }

        var lines = partfield.LineStrings;                                 // e.g. tram lines and fences
        var patterns = partfield.GuidanceGroups.SelectMany(g => g.Patterns).SelectMany(p => p.LineStrings);
        var guidanceBoundaries = partfield.GuidanceGroups
            .SelectMany(g => g.Polygons.Concat(g.Patterns.SelectMany(p => p.Polygons)));
        var flags = await set.ReadPointsAsync(partfield.Points, Ct);       // points of the partfield, e.g. flags
        var boundaryRings = new List<PointList>();
        foreach (var lineString in guidanceBoundaries.SelectMany(p => p.LineStrings))
        {
            boundaryRings.Add(await set.ReadPointsAsync(lineString.Points, Ct));
        }

        Assert.Equal([2, 4], rings.Select(r => r.Count));
        Assert.Equal(IsoLineStringType.TramLine, Assert.Single(lines).Type);
        Assert.Equal(IsoLineStringType.GuidancePattern, Assert.Single(patterns).Type);
        Assert.Equal([47.50, 47.501], boundaryRings.Select(r => r[0].Latitude));
        Assert.Equal(47.515, Assert.Single(flags).Latitude);
    }

    private static string Ring(int type, double south, double west, double north, double east) =>
        string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            """<LSG A="{0}"><PNT A="2" C="{1}" D="{2}"/><PNT A="2" C="{1}" D="{4}"/><PNT A="2" C="{3}" D="{4}"/><PNT A="2" C="{3}" D="{2}"/></LSG>""",
            type,
            south,
            west,
            north,
            east);

    private static async Task<TaskDataSet> LoadAsync()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + Partfield + "</ISO11783_TaskData>"));
        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }
}
