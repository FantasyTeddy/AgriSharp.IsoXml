using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Areas and lengths on WGS 84, and the region a partfield covers.</summary>
public sealed class GeometryTests
{
    private const string Root4 =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    // The exact WGS 84 area of the box between latitudes 47.5° and 47.51° and longitudes 8.5° and 8.51°:
    // a²/2 · Δλ · (q(φ2) − q(φ1)), with q of the authalic latitude.
    private const double BoxArea = 837595.4161070127;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static GeoPosition[] Box => [new(47.5, 8.5), new(47.5, 8.51), new(47.51, 8.51), new(47.51, 8.5)];

    private static GeoPosition[] AcrossTheDateLine =>
        [new(47.5, 179.995), new(47.5, -179.995), new(47.51, -179.995), new(47.51, 179.995)];

    [Fact]
    public void The_area_of_a_ring_is_that_on_the_ellipsoid_whichever_way_it_runs_and_whether_closed_or_not()
    {
        Assert.Equal(BoxArea, GeoMeasure.Area(Box), BoxArea * 1e-8);
        Assert.Equal(GeoMeasure.Area(Box), GeoMeasure.Area([.. Box.AsEnumerable().Reverse()]), 1e-6);
        Assert.Equal(GeoMeasure.Area(Box), GeoMeasure.Area([.. Box, Box[0]]), 1e-6);
        Assert.Equal(GeoMeasure.Area(Box), GeoMeasure.Area([.. Box.Select(p => new PointRecord(p.Latitude, p.Longitude))]), 1e-6);
    }

    [Fact]
    public void A_small_ring_at_another_latitude_matches_the_exact_area_closely()
    {
        // 60° to 60.001°, 10° to 10.002°: about 111 m × 111 m; exact area from the closed form.
        GeoPosition[] ring = [new(60, 10), new(60, 10.002), new(60.001, 10.002), new(60.001, 10)];

        Assert.Equal(12433.424961050303, GeoMeasure.Area(ring), 1e-4);
    }

    [Fact]
    public void A_ring_across_the_180th_meridian_has_the_area_of_the_same_ring_elsewhere()
    {
        Assert.Equal(BoxArea, GeoMeasure.Area(AcrossTheDateLine), BoxArea * 1e-8);
    }

    [Fact]
    public void Fewer_than_three_different_positions_have_no_area()
    {
        GeoPosition[] closedLine = [new(47.5, 8.5), new(47.6, 8.5), new(47.5, 8.5)];
        GeoPosition[] samePosition = [new(47.5, 8.5), new(47.5, 8.5), new(47.5, 8.5), new(47.5, 8.5)];

        Assert.Equal(0, GeoMeasure.Area(closedLine));
        Assert.Equal(0, GeoMeasure.Area(samePosition));
        Assert.Equal(0, GeoMeasure.Area(Array.Empty<GeoPosition>()));
    }

    [Fact]
    public void Lengths_are_those_on_the_ellipsoid_within_a_millimetre_per_kilometre()
    {
        // References: Vincenty's inverse on WGS 84.
        Assert.Equal(18714.913857466254, GeoMeasure.Length([new GeoPosition(47.5, 8.5), new GeoPosition(47.6, 8.7)]), 0.02);
        Assert.Equal(
            8646.163074156688,
            GeoMeasure.Length([new PointRecord(47.5, 8.5), new PointRecord(47.5, 8.6), new PointRecord(47.51, 8.6)]),
            0.01);
        Assert.Equal(2226.3898155843535, GeoMeasure.Length([new GeoPosition(0, 179.99), new GeoPosition(0, -179.99)]), 0.002);
        Assert.Equal(0, GeoMeasure.Length([new GeoPosition(47.5, 8.5)]));
        Assert.Equal(0, GeoMeasure.Length([new GeoPosition(47.5, 8.5), new GeoPosition(47.5, 8.5)]));
    }

    [Fact]
    public async Task The_region_holds_the_rings_of_all_partfield_boundary_polygons_and_no_others()
    {
        // Two parts; a hole of the first part in a polygon of its own; an obstacle; a tramline in the boundary polygon.
        var xml = Root4 + """
            <PFD A="PFD1" C="F" D="1">
              <PLN A="1">
                <LSG A="1"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.5" D="8.51"/><PNT A="2" C="47.51" D="8.51"/><PNT A="2" C="47.51" D="8.5"/></LSG>
                <LSG A="3"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.51" D="8.51"/></LSG>
              </PLN>
              <PLN A="6">
                <LSG A="1"><PNT A="2" C="47.502" D="8.502"/><PNT A="2" C="47.502" D="8.503"/><PNT A="2" C="47.503" D="8.503"/></LSG>
              </PLN>
              <PLN A="1">
                <LSG A="2"><PNT A="2" C="47.505" D="8.505"/><PNT A="2" C="47.505" D="8.506"/><PNT A="2" C="47.506" D="8.506"/><PNT A="2" C="47.506" D="8.505"/></LSG>
              </PLN>
              <PLN A="1">
                <LSG A="1"><PNT A="2" C="47.6" D="8.5"/><PNT A="2" C="47.6" D="8.51"/><PNT A="2" C="47.61" D="8.51"/><PNT A="2" C="47.61" D="8.5"/><PNT A="2" C="47.6" D="8.5"/></LSG>
              </PLN>
            </PFD></ISO11783_TaskData>
            """;
        var set = await LoadAsync(xml);
        var partfield = set.TaskData.Partfields[0];

        var region = await set.ReadRegionAsync(partfield, Ct);

        Assert.Empty(region.Diagnostics);
        Assert.Equal(2, region.Exteriors.Count);
        Assert.Equal([47.5, 47.6], region.Exteriors.Select(r => r[0].Latitude));
        Assert.Same(partfield.Polygons[0].LineStrings[0].Points[0], region.Exteriors[0].SourceOf(0));
        var hole = Assert.Single(region.Interiors);
        var expected = GeoMeasure.Area(region.Exteriors[0]) + GeoMeasure.Area(region.Exteriors[1]) - GeoMeasure.Area(hole);
        Assert.Equal(expected, GeoMeasure.Area(region), 1e-6);
        Assert.Equal(BoxArea, GeoMeasure.Area(region.Exteriors[0]), BoxArea * 1e-8);
    }

    [Fact]
    public async Task The_region_reads_the_points_of_binary_point_files()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Test";
        set.TaskData.ManagementSoftwareVersion = "1";
        var partfield = new IsoPartfield { Id = IsoId.Parse("PFD1"), Designator = "Field", Area = 1 };
        var polygon = new IsoPolygon { Type = IsoPolygonType.PartfieldBoundary };
        var ring = new IsoLineString { Type = IsoLineStringType.PolygonExterior };
        var point = new IsoPoint { Type = IsoPointType.Other };
        set.SetPointFile(point, [.. Box.Select(p => new PointRecord(p.Latitude, p.Longitude))]);
        ring.Points.Add(point);
        polygon.LineStrings.Add(ring);
        partfield.Polygons.Add(polygon);
        set.TaskData.Partfields.Add(partfield);

        var region = await set.ReadRegionAsync(partfield, Ct);

        Assert.Equal(4, Assert.Single(region.Exteriors).Count);
        Assert.Equal(BoxArea, GeoMeasure.Area(region), BoxArea * 1e-8);
    }

    [Fact]
    public async Task A_ring_that_loses_points_or_has_too_few_positions_is_kept_and_reported()
    {
        var xml = Root4 + """
            <PFD A="PFD1" C="F" D="1">
              <PLN A="1">
                <LSG A="1" F="LSG1"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.5"/><PNT A="2" C="47.51" D="8.51"/><PNT A="2" C="47.5" D="8.5"/></LSG>
                <LSG A="2"><PNT A="2" C="47.505" D="8.505"/><PNT A="2" C="47.505" D="8.506"/><PNT A="2" C="47.506" D="8.506"/></LSG>
              </PLN>
            </PFD></ISO11783_TaskData>
            """;
        var set = await LoadAsync(xml);

        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);

        Assert.Equal(3, Assert.Single(region.Exteriors).Count);
        Assert.Equal(
            [IsoXmlDiagnostics.PointWithoutPosition, IsoXmlDiagnostics.RingTooFewPositions],
            region.Diagnostics.Select(d => d.Descriptor));
        Assert.Equal("LSG LSG1 is a ring of 2 different positions; it needs at least 3 to enclose an area", region.Diagnostics[1].Message);
        Assert.Equal("ISO11783_TaskData/PFD[0]/PLN[0]/LSG[0]", region.Diagnostics[1].Location.ElementPath);
        Assert.Equal(-GeoMeasure.Area(region.Interiors[0]), GeoMeasure.Area(region), 1e-6);
    }

    [Fact]
    public async Task A_partfield_without_boundary_polygons_has_an_empty_region()
    {
        var set = await LoadAsync(Root4 + """<PFD A="PFD1" C="F" D="1"/></ISO11783_TaskData>""");

        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);

        Assert.Empty(region.Exteriors);
        Assert.Empty(region.Interiors);
        Assert.Equal(0, GeoMeasure.Area(region));
    }

    [Fact]
    public async Task Reading_the_region_of_a_partfield_of_another_set_is_refused()
    {
        var set = await LoadAsync(Root4 + """<PFD A="PFD1" C="F" D="1"/></ISO11783_TaskData>""");

        await Assert.ThrowsAsync<ArgumentException>(() => set.ReadRegionAsync(new IsoPartfield(), Ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => set.ReadRegionAsync(null!, Ct));
    }

    private static async Task<TaskDataSet> LoadAsync(string xml)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(xml));
        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }
}
