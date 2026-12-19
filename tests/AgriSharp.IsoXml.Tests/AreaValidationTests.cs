using System;
using System.Collections.Generic;
using System.IO;
#if NET
using System.IO.Compression;
#endif
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// <see cref="TaskDataSet.ValidateAsync"/> on rings and stated areas: rings of fewer than three positions (ISOX3003),
/// stated areas that differ by more than 1 % (ISOX3004) or are 0 (ISOX3005).
/// </summary>
public sealed class AreaValidationTests
{
    private const string Root4 =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    // The box 47.5°–47.51° × 8.5°–8.51° encloses 837595 m²; the hole 47.505°–47.506° × 8.505°–8.506°, 8376 m².
    private const string BoxRing =
        """<LSG A="1"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.5" D="8.51"/><PNT A="2" C="47.51" D="8.51"/><PNT A="2" C="47.51" D="8.5"/></LSG>""";

    private const string HoleRing =
        """<LSG A="2"><PNT A="2" C="47.505" D="8.505"/><PNT A="2" C="47.505" D="8.506"/><PNT A="2" C="47.506" D="8.506"/><PNT A="2" C="47.506" D="8.505"/></LSG>""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static GeoPosition[] Box => [new(47.5, 8.5), new(47.5, 8.51), new(47.51, 8.51), new(47.51, 8.5)];

    [Theory]
    [InlineData(837595)]
    [InlineData(830000)] // −0.9 %
    [InlineData(845000)] // +0.9 %
    [InlineData(829220)] // −1.0 %, rounded
    public async Task A_stated_area_within_one_percent_is_not_reported(uint stated)
    {
        var set = await LoadAsync(Partfield(stated, $"""<PLN A="1">{BoxRing}</PLN>"""));

        Assert.Empty(await AreaDiagnosticsAsync(set));
    }

    [Fact]
    public async Task A_partfield_area_that_differs_by_more_than_one_percent_is_a_warning()
    {
        var set = await LoadAsync(Partfield(900000, $"""<PLN A="1">{BoxRing}</PLN>"""));

        var diagnostic = Assert.Single(await AreaDiagnosticsAsync(set));

        Assert.Equal(IsoXmlDiagnostics.StatedAreaDiffers, diagnostic.Descriptor);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("IsoPartfield.Area (PFD.D) of PFD1 is 900000 m², 7.5 % more than the 837595 m² of its rings", diagnostic.Message);
        Assert.Equal("ISO11783_TaskData/PFD[0]", diagnostic.Location.ElementPath);
    }

    [Theory]
    [InlineData(846000u, "IsoPartfield.Area (PFD.D) of PFD1 is 846000 m², 1.0 % more than the 837595 m² of its rings")]
    [InlineData(829000u, "IsoPartfield.Area (PFD.D) of PFD1 is 829000 m², 1.0 % less than the 837595 m² of its rings")]
    public async Task A_difference_just_over_one_percent_is_reported_either_way(uint stated, string message)
    {
        var set = await LoadAsync(Partfield(stated, $"""<PLN A="1">{BoxRing}</PLN>"""));

        Assert.Equal(message, Assert.Single(await AreaDiagnosticsAsync(set)).Message);
    }

    [Fact]
    public async Task A_stated_area_of_zero_is_reported_on_its_own_with_the_computed_area()
    {
        var set = await LoadAsync(Partfield(0, $"""<PLN A="1" C="0">{BoxRing}</PLN>"""));

        var diagnostics = await AreaDiagnosticsAsync(set);

        Assert.All(diagnostics, d => Assert.Equal(IsoXmlDiagnostics.StatedAreaZero, d.Descriptor));
        Assert.Equal(
            [
                "IsoPolygon.Area (PLN.C) is 0, but its rings enclose 837595 m²; some writers state 0 when they do not know the area",
                "IsoPartfield.Area (PFD.D) of PFD1 is 0, but its rings enclose 837595 m²; some writers state 0 when they do not know the area",
            ],
            diagnostics.Select(d => d.Message));
        Assert.Equal(DiagnosticSeverity.Info, diagnostics[0].Severity);
    }

    [Fact]
    public async Task The_partfield_area_counts_all_boundary_polygons_and_their_holes_and_no_others()
    {
        // 837595 m² less the hole, about 829220 m²; the obstacle and the tramline do not count.
        var set = await LoadAsync(Partfield(
            829220,
            $"""<PLN A="1">{BoxRing}<LSG A="3"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.6" D="8.6"/></LSG></PLN>""",
            $"""<PLN A="6">{BoxRing}</PLN>""",
            $"""<PLN A="1">{HoleRing}</PLN>"""));

        Assert.Empty(await AreaDiagnosticsAsync(set));
    }

    [Fact]
    public async Task A_polygon_area_is_checked_against_its_own_rings()
    {
        // The polygon with only a hole encloses no area of its own, so its stated area is not compared.
        var set = await LoadAsync(Partfield(
            829220,
            $"""<PLN A="1" C="837595">{BoxRing}</PLN>""",
            $"""<PLN A="6" C="9000" E="PLN7">{BoxRing}{HoleRing}</PLN>""",
            $"""<PLN A="1" C="9000">{HoleRing}</PLN>"""));

        var diagnostic = Assert.Single(await AreaDiagnosticsAsync(set));

        Assert.Equal(IsoXmlDiagnostics.StatedAreaDiffers, diagnostic.Descriptor);
        Assert.Equal("IsoPolygon.Area (PLN.C) of PLN7 is 9000 m², 98.9 % less than the 829220 m² of its rings", diagnostic.Message);
        Assert.Equal("ISO11783_TaskData/PFD[0]/PLN[1]", diagnostic.Location.ElementPath);
    }

    [Fact]
    public async Task A_ring_of_fewer_than_three_positions_is_reported_in_any_polygon()
    {
        var set = await LoadAsync(Partfield(
            837595,
            $"""<PLN A="1">{BoxRing}</PLN>""",
            """<PLN A="6"><LSG A="1" F="LSG9"><PNT A="2" C="47.501" D="8.501"/><PNT A="2" C="47.502" D="8.502"/><PNT A="2" C="47.501" D="8.501"/></LSG></PLN>"""));

        var diagnostic = Assert.Single(await AreaDiagnosticsAsync(set));

        Assert.Equal(IsoXmlDiagnostics.RingTooFewPositions, diagnostic.Descriptor);
        Assert.Equal("LSG LSG9 is a ring of 2 different positions; it needs at least 3 to enclose an area", diagnostic.Message);
        Assert.Equal("ISO11783_TaskData/PFD[0]/PLN[1]/LSG[0]", diagnostic.Location.ElementPath);
    }

    [Fact]
    public async Task Rings_in_binary_point_files_are_read()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Test";
        set.TaskData.ManagementSoftwareVersion = "1";
        var partfield = new IsoPartfield { Id = IsoId.Parse("PFD1"), Designator = "Field", Area = 900000 };
        var polygon = new IsoPolygon { Type = IsoPolygonType.PartfieldBoundary };
        var ring = new IsoLineString { Type = IsoLineStringType.PolygonExterior };
        var point = new IsoPoint { Type = IsoPointType.Other };
        set.SetPointFile(point, [.. Box.Select(p => new PointRecord(p.Latitude, p.Longitude))]);
        ring.Points.Add(point);
        polygon.LineStrings.Add(ring);
        partfield.Polygons.Add(polygon);
        set.TaskData.Partfields.Add(partfield);

        var diagnostic = Assert.Single(await AreaDiagnosticsAsync(set));

        Assert.Equal("IsoPartfield.Area (PFD.D) of PFD1 is 900000 m², 7.5 % more than the 837595 m² of its rings", diagnostic.Message);
    }

    [Fact]
    public async Task Polygons_outside_partfields_are_checked_too()
    {
        var xml = Root4
            + $"""<TSK A="TSK1" G="1"><TZN A="1"><PLN A="3" C="9000">{BoxRing}</PLN></TZN></TSK>"""
            + $"""<PFD A="PFD1" C="F" D="837595"><PLN A="1">{BoxRing}</PLN><GGP A="GGP1"><PLN A="9" C="1">{BoxRing}</PLN></GGP></PFD>"""
            + "</ISO11783_TaskData>";
        var set = await LoadAsync(xml);

        var diagnostics = await AreaDiagnosticsAsync(set);

        Assert.Equal(
            ["ISO11783_TaskData/PFD[0]/GGP[0]/PLN[0]", "ISO11783_TaskData/TSK[0]/TZN[0]/PLN[0]"],
            diagnostics.Select(d => d.Location.ElementPath));
        Assert.All(diagnostics, d => Assert.Equal(IsoXmlDiagnostics.StatedAreaDiffers, d.Descriptor));
    }

    [Fact]
    public async Task What_reading_a_point_file_finds_is_reported_and_its_ring_is_not_compared()
    {
        var set = await LoadAsync(
            Partfield(900000, """<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN>"""),
            ("PNT00001.BIN", [.. BoxFile(), 0, 0, 0, 0]));

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var diagnostic = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileTruncated);
        Assert.Equal("PNT00001.BIN", diagnostic.Location.FilePath);
        Assert.DoesNotContain(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.StatedAreaDiffers);
    }

    [Theory]
    [InlineData("""<LSG A="3"><PNT A="2" C="" D="" J="PNT00001"/></LSG>""")]
    [InlineData("""<PLN A="1"><LSG A="3"><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN>""")]
    [InlineData("""<LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/></LSG>""")]
    [InlineData("""<PNT A="2" C="" D="" J="PNT00001"/>""")]
    [InlineData("""<GGP A="GGP1"><GPN A="GPN1" C="1"><LSG A="5"><PNT A="6" C="" D="" J="PNT00001"/></LSG></GPN></GGP>""")]
    public async Task A_point_file_outside_a_ring_is_read_too(string content)
    {
        var set = await LoadAsync(Partfield(900000, content), ("PNT00001.BIN", [.. BoxFile(), 0, 0, 0, 0]));

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var diagnostic = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileTruncated);
        Assert.Equal("PNT00001.BIN", diagnostic.Location.FilePath);
    }

    [Fact]
    public async Task A_point_file_of_a_treatment_zone_s_line_that_is_not_a_ring_is_read_too()
    {
        var xml = Root4
            + """<TSK A="TSK1" G="1"><TZN A="1"><PLN A="3"><LSG A="3"><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN></TZN></TSK>"""
            + "</ISO11783_TaskData>";
        var set = await LoadAsync(xml, ("PNT00001.BIN", [.. BoxFile(), 0, 0, 0, 0]));

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileTruncated);
    }

    [Fact]
    public async Task A_value_out_of_range_or_an_unknown_layout_outside_a_ring_is_reported()
    {
        var outOfRange = Box.SelectMany(p => Position(p).Concat(new byte[] { 255 })).ToArray();
        var set = await LoadAsync(
            Partfield(
                900000,
                """<LSG A="3"><PNT A="2" C="" D="" F="" J="PNT00001"/></LSG>""",
                """<LSG A="6"><PNT A="2" C="1" D="1" J="PNT00002"/></LSG>"""),
            ("PNT00001.BIN", outOfRange),
            ("PNT00002.BIN", BoxFile()));

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileValueOutOfRange);
        Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileLayoutUnknown);
    }

    [Fact]
    public async Task A_value_out_of_range_besides_the_positions_is_reported_and_the_area_still_compared()
    {
        // Each point holds its colour (PNT.F) in the file, here 255.
        var file = Box.SelectMany(p => Position(p).Concat(new byte[] { 255 })).ToArray();
        var set = await LoadAsync(
            Partfield(900000, """<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" F="" J="PNT00001"/></LSG></PLN>"""),
            ("PNT00001.BIN", file));

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileValueOutOfRange);
        Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.StatedAreaDiffers);
    }

    [Fact]
    public async Task A_point_file_shorter_than_its_source_declares_is_reported_and_validation_continues()
    {
        var xml = Encoding.UTF8.GetBytes(Partfield(900000, """<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN>""", $"""<PLN A="1" C="1">{BoxRing}</PLN>"""));
        var set = (await TaskDataSet.LoadAsync(new DeclaringSource(xml, BoxFile(), BoxFile().Length + 1), cancellationToken: Ct)).TaskDataSet;

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var diagnostic = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileNotRead);
        Assert.Equal("PNT00001.BIN", diagnostic.Location.FilePath);
        Assert.Contains("shorter than it declares", diagnostic.Message, StringComparison.Ordinal);
        var compared = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.StatedAreaDiffers);
        Assert.Equal("ISO11783_TaskData/PFD[0]/PLN[1]", compared.Location.ElementPath);
    }

#if NET
    // Only .NET checks the checksum of a zip entry.
    [Fact]
    public async Task A_damaged_point_file_in_a_zip_is_reported_and_validation_continues()
    {
        var xml = Partfield(900000, """<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN>""", $"""<PLN A="1" C="1">{BoxRing}</PLN>""");
        var points = BoxFile();
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in new[] { ("TASKDATA.XML", Encoding.UTF8.GetBytes(xml)), ("PNT00001.BIN", points) })
            {
                using var entry = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
                entry.Write(content, 0, content.Length);
            }
        }

        // The entry is stored, so its bytes are in the zip as they are: changing one breaks its checksum.
        var zip = buffer.ToArray();
        var start = Enumerable.Range(0, zip.Length - points.Length).Single(i => zip.Skip(i).Take(points.Length).SequenceEqual(points));
        zip[start] ^= 0xFF;
        var set = (await TaskDataSet.LoadAsync(new MemoryStream(zip), cancellationToken: Ct)).TaskDataSet;

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var diagnostic = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileNotRead);
        Assert.Equal("PNT00001.BIN", diagnostic.Location.FilePath);
        Assert.Contains("checksum", diagnostic.Message, StringComparison.Ordinal);
        var compared = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.StatedAreaDiffers);
        Assert.Equal("ISO11783_TaskData/PFD[0]/PLN[1]", compared.Location.ElementPath);
        await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadPointsAsync(set.TaskData.Partfields[0].Polygons[0].LineStrings[0].Points, Ct));
    }
#endif

    [Fact]
    public async Task A_point_file_that_cannot_be_read_from_storage_is_reported_and_validation_continues()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "isoxml-area-" + Guid.NewGuid().ToString("N")));
        try
        {
            var xml = Partfield(900000, """<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN>""", $"""<PLN A="1" C="1">{BoxRing}</PLN>""");
            File.WriteAllText(Path.Combine(folder.FullName, "TASKDATA.XML"), xml, new UTF8Encoding(false));
            File.WriteAllBytes(Path.Combine(folder.FullName, "PNT00001.BIN"), BoxFile());
            var set = (await TaskDataSet.LoadAsync(folder.FullName, cancellationToken: Ct)).TaskDataSet;
            File.Delete(Path.Combine(folder.FullName, "PNT00001.BIN"));

            var validation = await set.ValidateAsync(cancellationToken: Ct);

            var diagnostic = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileNotRead);
            Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
            Assert.Equal("PNT00001.BIN", diagnostic.Location.FilePath);
            Assert.StartsWith("The point file 'PNT00001.BIN' cannot be read (", diagnostic.Message, StringComparison.Ordinal);
            Assert.EndsWith("); its points are not checked", diagnostic.Message, StringComparison.Ordinal);

            // The other polygon is still compared; the partfield is not, as one of its rings is unknown.
            var compared = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.StatedAreaDiffers);
            Assert.Equal("ISO11783_TaskData/PFD[0]/PLN[1]", compared.Location.ElementPath);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Areas_are_not_compared_when_a_ring_cannot_be_read_completely()
    {
        // The missing file leaves the partfield's area unknown, though its other polygon can be read.
        var missingFile = Partfield(
            1,
            """<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00009"/></LSG></PLN>""",
            $"""<PLN A="1">{BoxRing}</PLN>""");
        var pointWithoutPosition = Partfield(
            1,
            """<PLN A="1" C="1"><LSG A="1"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.5"/><PNT A="2" C="47.51" D="8.51"/><PNT A="2" C="47.51" D="8.5"/></LSG></PLN>""");

        Assert.Empty(await AreaDiagnosticsAsync(await LoadAsync(missingFile)));
        Assert.Empty(await AreaDiagnosticsAsync(await LoadAsync(pointWithoutPosition)));
    }

    [Fact]
    public async Task A_boundary_polygon_without_rings_does_not_keep_the_partfield_from_being_compared()
    {
        var set = await LoadAsync(Partfield(
            900000,
            $"""<PLN A="1">{BoxRing}</PLN>""",
            """<PLN A="1"><LSG A="3"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.6" D="8.6"/></LSG></PLN>"""));

        Assert.Equal(IsoXmlDiagnostics.StatedAreaDiffers, Assert.Single(await AreaDiagnosticsAsync(set)).Descriptor);
    }

    [Fact]
    public async Task Validation_stops_when_cancelled()
    {
        var set = await LoadAsync(Partfield(900000, $"""<PLN A="1">{BoxRing}</PLN>"""));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => set.ValidateAsync(cancellationToken: new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task A_partfield_without_rings_is_not_compared()
    {
        var set = await LoadAsync(Partfield(5000, """<PLN A="6"><LSG A="3"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.6" D="8.6"/></LSG></PLN>"""));

        Assert.Empty(await AreaDiagnosticsAsync(set));
    }

    // Validation computes a partfield's area from its polygons' rings itself; it must count the rings ReadRegionAsync reads.
    [Theory]
    [InlineData("""<PLN A="1">{box}{hole}</PLN>""")]
    [InlineData("""<PLN A="1">{box}</PLN><PLN A="1">{far}{hole}</PLN>""")]
    [InlineData("""<PLN A="1">{box}</PLN><PLN A="1">{hole}</PLN>""")]
    [InlineData("""<PLN A="1">{box}</PLN><PLN A="3">{far}</PLN><PLN A="6">{far}</PLN>""")]
    [InlineData("""<PLN A="1">{box}<LSG A="7">{farPoints}</LSG><LSG A="9">{farPoints}</LSG></PLN>""")]
    [InlineData("""<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/></LSG>{hole}</PLN><PLN A="1">{far}</PLN>""")]
    [InlineData("""<PLN A="1">{box}</PLN><LSG A="1">{farPoints}</LSG>""")]
    [InlineData("""<PLN A="1">{box}</PLN><PLN A="1"><LSG A="7">{farPoints}</LSG></PLN>""")]
    public async Task A_partfield_area_is_compared_with_the_area_of_the_region_read(string polygons)
    {
        const string farPoints =
            """<PNT A="2" C="47.52" D="8.5"/><PNT A="2" C="47.52" D="8.52"/><PNT A="2" C="47.53" D="8.52"/><PNT A="2" C="47.53" D="8.5"/>""";
        var xml = new StringBuilder(polygons).Replace("{box}", BoxRing).Replace("{hole}", HoleRing).Replace("{farPoints}", farPoints)
            .Replace("{far}", $"<LSG A=\"1\">{farPoints}</LSG>").ToString();
        var set = await LoadAsync(Partfield(1, xml), ("PNT00001.BIN", BoxFile()));
        var partfield = Assert.Single(set.TaskData.Partfields);

        var region = await set.ReadRegionAsync(partfield, Ct);
        var computed = Assert.Single(await AreaDiagnosticsAsync(set), d => d.Element == partfield).Arguments[3];

        Assert.Equal(Math.Round(GeoMeasure.Area(region)), computed);
    }

    private static string Partfield(uint area, params string[] polygons) =>
        Root4 + $"""<PFD A="PFD1" C="F" D="{area}">{string.Concat(polygons)}</PFD></ISO11783_TaskData>""";

    private static async Task<Diagnostic[]> AreaDiagnosticsAsync(TaskDataSet set)
    {
        DiagnosticDescriptor[] area = [IsoXmlDiagnostics.RingTooFewPositions, IsoXmlDiagnostics.StatedAreaDiffers, IsoXmlDiagnostics.StatedAreaZero];
        return [.. (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics.Where(d => area.Contains(d.Descriptor))];
    }

    // The box as a point file of positions only: each a little-endian 64-bit integer of 10⁻¹⁶ degrees.
    private static byte[] BoxFile() => [.. Box.SelectMany(Position)];

    private static byte[] Position(GeoPosition position) =>
        [.. Coordinate(position.Latitude), .. Coordinate(position.Longitude)];

    private static byte[] Coordinate(double degrees)
    {
        var bytes = BitConverter.GetBytes((long)((decimal)degrees * 10_000_000_000_000_000m));
        return BitConverter.IsLittleEndian ? bytes : [.. bytes.AsEnumerable().Reverse()];
    }

    private static async Task<TaskDataSet> LoadAsync(string xml, params (string Name, byte[] Content)[] files)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(xml));
        foreach (var (name, content) in files)
        {
            store.SetFile(name, content);
        }

        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }

    /// <summary>A source of TASKDATA.XML and PNT00001.BIN that declares the point file's length as given.</summary>
    private sealed class DeclaringSource(byte[] taskData, byte[] points, long declaredLength) : ITaskDataSource
    {
        public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default) =>
            new([new TaskDataFile("TASKDATA.XML", taskData.Length), new TaskDataFile("PNT00001.BIN", declaredLength)]);

        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
            new(new MemoryStream(path == "TASKDATA.XML" ? taskData : points));
    }
}
