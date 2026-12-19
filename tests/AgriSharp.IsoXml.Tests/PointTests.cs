using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Partfields, polygons, line strings and points, and binary point files (PNT with J).</summary>
public sealed class PointTests
{
    private const string Root4 =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Root3 =
        """<ISO11783_TaskData VersionMajor="3" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    // 47.5° and 8.5° in 10^-16 degrees, little-endian.
    private static readonly byte[] North475 = [0x00, 0x80, 0x4f, 0xbc, 0xfb, 0x89, 0x97, 0x06];
    private static readonly byte[] East85 = [0x00, 0x80, 0xe8, 0xb5, 0x0c, 0xfb, 0x2d, 0x01];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_partfield_with_its_geometry_is_typed_and_written_back_unchanged()
    {
        var xml = Root4 + """
            <CTP A="CTP1" B="Wheat"/>
            <CTR A="CTR1" B="Miller"/>
            <FRM A="FRM1" B="Hilltop" I="CTR1"/>
            <PFD A="PFD1" B="X-7" C="North field" D="52000" E="CTR1" F="FRM1" G="CTP1">
              <PLN A="1" B="Boundary" C="52000" D="3" E="PLN1">
                <LSG A="1" F="LSG1">
                  <PNT A="2" C="47.500100000" D="8.500200000"/>
                  <PNT A="2" C="47.500300000" D="8.500900000" E="410000" F="4" G="PNT1" H="0.02" I="0.05"/>
                </LSG>
                <LSG A="2" C="3000" D="120000"><PNT A="2" C="47.5002" D="8.5005"/><PNT A="2" C="47.5003" D="8.5006"/></LSG>
              </PLN>
              <LSG A="7"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.6" D="8.5"/></LSG>
              <PNT A="3" B="Gate" C="47.5002" D="8.5001"/>
              <GGP A="GGP1"/>
            </PFD>
            <PFD A="PFD2" C="North field, east part" D="20000" I="PFD1"/>
            <TSK A="TSK1" E="PFD2" G="1"><TZN A="1"><PLN A="2"><LSG A="1"><PNT A="2" C="47.5" D="8.5"/></LSG></PLN></TZN></TSK>
            </ISO11783_TaskData>
            """;
        var (set, load) = await LoadAsync(xml);

        Assert.DoesNotContain(load.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        var partfield = set.TaskData.Partfields[0];
        Assert.Equal(("X-7", "North field", 52000u), (partfield.Code, partfield.Designator, partfield.Area));
        Assert.Same(set.TaskData.Customers[0], partfield.Customer!.Target);
        Assert.Same(set.TaskData.Farms[0], partfield.Farm!.Target);
        Assert.Same(partfield, set.TaskData.Partfields[1].Field!.Target);
        Assert.Same(set.TaskData.Partfields[1], set.TaskData.Tasks[0].Partfield!.Target);
        Assert.Same(set.TaskData.CropTypes[0], partfield.CropType!.Target);
        Assert.Empty(partfield.GetUnknownElements());
        Assert.Equal("GGP1", Assert.Single(partfield.GuidanceGroups).Id?.ToString());

        var polygon = partfield.Polygons[0];
        Assert.Equal((IsoPolygonType.PartfieldBoundary, "Boundary", 52000u, (byte)3, "PLN1"), (polygon.Type, polygon.Designator, polygon.Area, polygon.Colour, polygon.Id?.ToString()));
        Assert.Equal([IsoLineStringType.PolygonExterior, IsoLineStringType.PolygonInterior], polygon.LineStrings.Select(l => l.Type));
        Assert.Equal((3000u, 120000u), (polygon.LineStrings[1].Width, polygon.LineStrings[1].Length));
        var point = polygon.LineStrings[0].Points[1];
        Assert.Equal((47.5003, 8.5009, 410000L, (byte)4, "PNT1", 0.02, 0.05), (point.Latitude!.Value, point.Longitude!.Value, point.Height!.Value, point.Colour!.Value, point.Id!.ToString(), point.HorizontalAccuracy!.Value, point.VerticalAccuracy!.Value));
        Assert.False(point.IsPointFile);
        Assert.Equal(IsoLineStringType.Fence, partfield.LineStrings[0].Type);
        Assert.Equal(IsoPointType.FieldAccess, partfield.Points[0].Type);
        Assert.Equal(IsoPolygonType.TreatmentZone, set.TaskData.Tasks[0].TreatmentZones[0].Polygons[0].Type);

        Assert.Equal(Normalize(xml), Normalize(await SaveXmlAsync(set)));
    }

    [Fact]
    public async Task Empty_values_of_a_version_4_point_are_kept_without_a_diagnostic()
    {
        var (set, load) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" E="" J="PNT00001" K="0"/>"""), ("PNT00001.BIN", []));

        Assert.Empty(load.Diagnostics);
        var point = set.TaskData.Partfields[0].LineStrings[0].Points[0];
        Assert.True(point.IsPointFile);
        Assert.Equal((IsoPointType?)IsoPointType.Other, point.Type);
        Assert.Null(point.Latitude);
        Assert.Null(point.Height);
        Assert.Contains("""<PNT A="2" C="" D="" E="" J="PNT00001" K="0" />""", await SaveXmlAsync(set), StringComparison.Ordinal);

        point.FileName = null;
        point.Height = 5;
        Assert.Contains("""<PNT A="2" C="" D="" E="5" K="0" />""", await SaveXmlAsync(set), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_value_is_reported_when_written_as_version_3()
    {
        var (set, _) = await LoadAsync(Root3 + """<PFD A="PFD1" C="F" D="1"><PNT A="1" C="" D="8.5"/></PFD></ISO11783_TaskData>""");

        var save = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        var diagnostic = Assert.Single(save.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion);
        Assert.Contains("An empty value of IsoPoint.Latitude (PNT.C)", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_point_file_is_a_file_of_the_set()
    {
        var (set, load) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" J="PNT00001" K="99"/>"""), ("PNT00001.BIN", Concat(North475, East85)));

        Assert.NotNull(set.Files.Find("PNT00001.BIN"));
        Assert.Contains(load.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.FileLengthMismatch);
        var (missing, missingLoad) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" J="PNT00002"/>"""));
        Assert.Contains(missingLoad.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ReferencedFileMissing);

        var store = new MemoryTaskDataStore();
        _ = await set.SaveAsync(store, cancellationToken: Ct);
        Assert.Equal(16, store.GetFile("PNT00001.BIN").Length);
        Assert.Contains("""K="16" """, Encoding.UTF8.GetString(store.GetFile("TASKDATA.XML")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Point_files_of_guidance_groups_and_patterns_are_files_of_the_set()
    {
        var xml = Root4 + """
            <PFD A="PFD1" C="F" D="1"><GGP A="GGP1">
              <GPN A="GPN1" C="1"><LSG A="5"><PNT A="6" C="" D="" J="PNT00001" K="99"/></LSG>
                <PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00002"/></LSG></PLN></GPN>
              <PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00003" K="16"/></LSG></PLN>
            </GGP></PFD></ISO11783_TaskData>
            """;
        var (set, load) = await LoadAsync(xml, ("PNT00001.BIN", Concat(North475, East85)), ("PNT00003.BIN", Concat(North475, East85)));
        var pattern = set.TaskData.Partfields[0].GuidanceGroups[0].Patterns[0];

        Assert.Contains(load.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.FileLengthMismatch);
        Assert.Contains(load.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ReferencedFileMissing && d.Message.Contains("PNT00002", StringComparison.Ordinal));
        Assert.NotNull(set.Files.Find("PNT00003.BIN"));
        Assert.Equal([47.5], (await set.ReadPointsAsync(pattern.LineStrings[0].Points, Ct)).Select(p => p.Latitude));
        set.SetPointFile(pattern.LineStrings[0].Points[0], [new PointRecord(47.6, 8.6)]);
        var point = new IsoPoint { Type = IsoPointType.Other };
        set.SetPointFile(point, [new PointRecord(47.7, 8.7)]);
        Assert.Equal("PNT00004", point.FileName);
    }

    [Fact]
    public async Task Points_of_a_line_string_include_the_points_of_its_files_in_place()
    {
        var file = Concat(Record(1, 47.5, 8.5), Record(5, 47.6, 8.6), Record(9, 47.7, 8.7));
        var (set, _) = await LoadAsync(
            Lsg("""<PNT A="2" C="47.4" D="8.4"/><PNT A="" C="" D="" F="3" B="Edge" J="PNT00001"/><PNT A="1" C="47.8" D="8.8" E="7"/>"""),
            ("PNT00001.BIN", file));
        var lineString = set.TaskData.Partfields[0].LineStrings[0];

        var points = await set.ReadPointsAsync(lineString.Points, Ct);

        Assert.Empty(points.Diagnostics);
        Assert.Equal([47.4, 47.5, 47.6, 47.7, 47.8], points.Select(p => p.Latitude));
        Assert.Equal([8.4, 8.5, 8.6, 8.7, 8.8], points.Select(p => p.Longitude));
        Assert.Equal([IsoPointType.Other, IsoPointType.Flag, IsoPointType.Obstacle, IsoPointType.GuidancePoint, IsoPointType.Flag], points.Select(p => p.Type!.Value));
        Assert.Equal([null, (byte)3, (byte)3, (byte)3, null], points.Select(p => p.Colour));
        Assert.Equal(7, points[4].Height);
        Assert.Same(lineString.Points[1], points.SourceOf(2));
        Assert.Same(lineString.Points[2], points.SourceOf(4));
        Assert.True(points[0] == new PointRecord(points[0].Latitude, points[0].Longitude) { Type = points[0].Type });
    }

    [Fact]
    public async Task A_point_file_decodes_the_documented_example_and_every_field()
    {
        var record = Concat([3], North475, East85, Int32(-1234), [7], UInt16(25), UInt16(65000));
        var (set, _) = await LoadAsync(Lsg("""<PNT A="" C="" D="" E="" F="" H="" I="" J="PNT00001"/>"""), ("PNT00001.BIN", record));

        var point = Assert.Single(await set.ReadPointsAsync(set.TaskData.Partfields[0].LineStrings[0].Points, Ct));

        Assert.Equal((47.5, 8.5, IsoPointType.FieldAccess, -1234L, (byte)7, 0.025, 65.0), (point.Latitude, point.Longitude, point.Type!.Value, point.Height!.Value, point.Colour!.Value, point.HorizontalAccuracy!.Value, point.VerticalAccuracy!.Value));
    }

    [Fact]
    public async Task A_partfield_reads_its_own_points()
    {
        var (set, _) = await LoadAsync(
            Root4 + """<PFD A="PFD1" C="F" D="1"><LSG A="7"><PNT A="2" C="1" D="1"/></LSG><PNT A="1" C="47.1" D="8.1"/><PNT A="1" C="" D="" J="PNT00001"/></PFD></ISO11783_TaskData>""",
            ("PNT00001.BIN", Concat(North475, East85)));

        var points = await set.ReadPointsAsync(set.TaskData.Partfields[0].Points, Ct);

        Assert.Equal([47.1, 47.5], points.Select(p => p.Latitude));
    }

    [Fact]
    public async Task A_file_ending_within_a_point_gives_its_whole_points_and_an_error()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" J="PNT00001"/>"""), ("PNT00001.BIN", Concat(North475, East85, North475)));

        var points = await set.ReadPointsAsync(set.TaskData.Partfields[0].LineStrings[0].Points, Ct);

        Assert.Equal(47.5, Assert.Single(points).Latitude);
        var diagnostic = Assert.Single(points.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.PointFileTruncated, diagnostic.Descriptor);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("has 24 bytes, which is not a whole number of 16-byte points; the 8 bytes", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_point_without_a_position_is_left_out_with_an_error()
    {
        var (set, load) = await LoadAsync(Lsg("""<PNT A="2" C="47.1" D="8.1"/><PNT A="2" C="" D="8.2"/><PNT A="2" C="47.3"/><PNT A="2" C="47.4" D="8.4"/>"""));

        var points = await set.ReadPointsAsync(set.TaskData.Partfields[0].LineStrings[0].Points, Ct);

        Assert.Equal([47.1, 47.4], points.Select(p => p.Latitude));
        Assert.Equal(2, points.Diagnostics.Count);
        Assert.All(points.Diagnostics, d => Assert.Equal(IsoXmlDiagnostics.PointWithoutPosition, d.Descriptor));
        Assert.Contains("no readable latitude", points.Diagnostics[0].Message, StringComparison.Ordinal);
        Assert.Contains("no readable longitude", points.Diagnostics[1].Message, StringComparison.Ordinal);
        Assert.Contains(load.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute);
    }

    [Fact]
    public async Task A_missing_point_file_is_refused()
    {
        var (missing, _) = await LoadAsync(Lsg("""<PNT A="2" C="47" D="8"/><PNT A="2" C="" D="" J="PNT00001"/>"""));

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => missing.ReadPointsAsync(missing.TaskData.Partfields[0].LineStrings[0].Points, Ct));
    }

    [Fact]
    public async Task A_point_file_of_unknown_layout_is_left_out_with_an_error()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="47" D="8" J="PNT00001"/><PNT A="2" C="48" D="9"/>"""), ("PNT00001.BIN", new byte[16]));
        var lineString = set.TaskData.Partfields[0].LineStrings[0];

        var points = await set.ReadPointsAsync(lineString.Points, Ct);

        Assert.Equal(48.0, Assert.Single(points).Latitude);
        Assert.Same(lineString.Points[1], points.SourceOf(0));
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(points.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileLayoutUnknown).Severity);
        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadPointFileAsync(lineString.Points[0], Ct));
    }

    [Fact]
    public async Task Elements_of_another_task_data_are_refused()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="47" D="8"/>"""));

        _ = await Assert.ThrowsAsync<ArgumentException>(() => set.ReadPointsAsync(new IsoLineString().Points, Ct));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => set.ReadPointsAsync(new IsoPartfield().Points, Ct));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => set.ReadPointFileAsync(set.TaskData.Partfields[0].LineStrings[0].Points[0], Ct));
    }

    [Fact]
    public async Task Reading_a_point_file_alone_gives_only_what_the_file_holds()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" E="" F="5" J="PNT00001"/>"""), ("PNT00001.BIN", Concat(North475, East85, Int32(300))));
        var point = set.TaskData.Partfields[0].LineStrings[0].Points[0];

        var records = await set.ReadPointFileAsync(point, Ct);
        var record = Assert.Single(records);

        Assert.Equal((47.5, 8.5, 300L), (record.Latitude, record.Longitude, record.Height!.Value));
        Assert.Equal((null, null, null, null), (record.Type, record.Colour, record.HorizontalAccuracy, record.VerticalAccuracy));
        Assert.Same(point, records.SourceOf(0));
    }

    [Fact]
    public async Task Reading_a_point_file_alone_needs_both_coordinates_in_the_file()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="47" D="" J="PNT00001"/>"""), ("PNT00001.BIN", East85));
        var lineString = set.TaskData.Partfields[0].LineStrings[0];

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadPointFileAsync(lineString.Points[0], Ct));
        Assert.Equal((47.0, 8.5), (await set.ReadPointsAsync(lineString.Points, Ct)).Select(p => (p.Latitude, p.Longitude)).Single());
    }

    [Fact]
    public async Task A_new_point_file_gets_its_file_and_its_empty_attributes()
    {
        var (set, lineString) = NewSet();
        var point = new IsoPoint { Type = IsoPointType.Other, Designator = "Boundary" };

        set.SetPointFile(point, [new PointRecord(47.5, 8.5) { Height = 410_000 }, new PointRecord(47.6, 8.6) { Height = -2 }]);
        lineString.Points.Add(point);

        Assert.Equal(("PNT00001", 40u), (point.FileName, point.FileLength));
        Assert.Null(point.Height);
        var store = new MemoryTaskDataStore();
        var save = await set.SaveAsync(store, cancellationToken: Ct);
        Assert.Empty(save.Diagnostics);
        Assert.Contains("""<PNT A="2" B="Boundary" C="" D="" E="" J="PNT00001" K="40" />""", Encoding.UTF8.GetString(store.GetFile("TASKDATA.XML")), StringComparison.Ordinal);
        Assert.Equal(Concat(North475, East85, Int32(410_000)), store.GetFile("PNT00001.BIN").Take(20).ToArray());

        var reloaded = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        var points = await reloaded.ReadPointsAsync(reloaded.TaskData.Partfields[0].LineStrings[0].Points, Ct);
        Assert.Equal([(47.5, 8.5, 410_000L, IsoPointType.Other), (47.6, 8.6, -2L, IsoPointType.Other)], points.Select(p => (p.Latitude, p.Longitude, p.Height!.Value, p.Type!.Value)));
    }

    [Fact]
    public async Task A_point_file_can_be_read_changed_and_written_back()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" J="PNT00007" K="16"/>"""), ("PNT00007.BIN", Concat(North475, East85)));
        var point = set.TaskData.Partfields[0].LineStrings[0].Points[0];

        var records = await set.ReadPointFileAsync(point, Ct);
        set.SetPointFile(point, records.Append(new PointRecord(47.6, 8.6)));

        Assert.Equal(("PNT00007", 32u), (point.FileName, point.FileLength));
        Assert.Equal(32, set.Files.Find("PNT00007.BIN")!.Length);
        Assert.Equal([47.5, 47.6], (await set.ReadPointFileAsync(point, Ct)).Select(p => p.Latitude));
    }

    [Fact]
    public void Writing_a_point_file_refuses_unclear_or_invalid_records_and_changes_nothing()
    {
        var (set, lineString) = NewSet();
        var existing = new IsoPoint { Type = IsoPointType.Other, FileName = "PNT00001" };
        lineString.Points.Add(existing);
        set.SetPointFile(existing, [new PointRecord(1, 1)]);
        var point = new IsoPoint { Colour = 4 };

        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, 1) { Height = 1 }, new PointRecord(2, 2)]));
        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, 1) { Colour = 5 }]));
        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(91, 1)]));
        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, double.NaN)]));
        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, 1) { HorizontalAccuracy = 66 }]));
        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, 1) { Type = (IsoPointType)12 }]));
        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, 1) { Height = int.MinValue }]));
        _ = Assert.Throws<InvalidOperationException>(() => set.SetPointFile(new IsoPoint { Type = IsoPointType.Flag, FileName = "PNT00001" }, [new PointRecord(1, 1)]));
        _ = Assert.Throws<InvalidOperationException>(() => set.SetPointFile(new IsoPoint { Type = IsoPointType.Flag, FileName = "CON" }, [new PointRecord(1, 1)]));

        Assert.Null(point.FileName);
        Assert.Equal((byte?)4, point.Colour);
        _ = Assert.Single(set.Files, f => f.Name.EndsWith(".BIN", StringComparison.Ordinal));
    }

    [Fact]
    public void Point_files_need_version_4()
    {
        var set = new TaskDataSet(IsoVersion.V3, IsoDataTransferOrigin.Fmis);

        _ = Assert.Throws<InvalidOperationException>(() => set.SetPointFile(new IsoPoint { Type = IsoPointType.Flag }, [new PointRecord(1, 1)]));
    }

    [Fact]
    public void An_attribute_the_file_no_longer_holds_is_no_longer_empty()
    {
        var (set, lineString) = NewSet();
        var point = new IsoPoint { Type = IsoPointType.Flag };
        lineString.Points.Add(point);
        set.SetPointFile(point, [new PointRecord(1, 1) { Height = 3 }]);

        set.SetPointFile(point, [new PointRecord(1, 1)]);

        Assert.False(point.IsEmpty("E"));
        Assert.True(point.IsEmpty("C"));
        Assert.Equal(16u, point.FileLength);
    }

    [Fact]
    public async Task Partfields_in_an_external_file_are_read_with_their_point_files()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root4 + """<XFR A="PFD00001" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("PFD00001.XML", Encoding.UTF8.GetBytes("""<XFC><PFD A="PFD1" C="F" D="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001" K="16"/></LSG></PFD></XFC>"""));
        store.SetFile("PNT00001.BIN", Concat(North475, East85));

        var load = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var partfield = Assert.Single(load.TaskDataSet.TaskData.Partfields);
        var point = Assert.Single(await load.TaskDataSet.ReadPointsAsync(partfield.LineStrings[0].Points, Ct));

        Assert.Empty(load.Diagnostics);
        Assert.Equal((47.5, 8.5), (point.Latitude, point.Longitude));
    }

    [Fact]
    public async Task Point_files_under_polygons_of_partfields_and_treatment_zones_are_files_of_the_set()
    {
        var xml = Root4 + """
            <PFD A="PFD1" C="F" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001" K="16"/></LSG></PLN></PFD>
            <TSK A="TSK1" G="1"><TZN A="1"><PLN A="2"><LSG A="1"><PNT A="2" C="" D="" J="PNT00002" K="16"/></LSG></PLN></TZN></TSK>
            </ISO11783_TaskData>
            """;
        var (set, load) = await LoadAsync(xml, ("PNT00001.BIN", Concat(North475, East85)), ("PNT00002.BIN", Concat(North475, East85, North475)));

        Assert.NotNull(set.Files.Find("PNT00001.BIN"));
        Assert.NotNull(set.Files.Find("PNT00002.BIN"));
        Assert.Single(load.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.FileLengthMismatch);
        var zoneLine = set.TaskData.Tasks[0].TreatmentZones[0].Polygons[0].LineStrings[0];
        Assert.Equal(47.5, Assert.Single(await set.ReadPointsAsync(zoneLine.Points, Ct)).Latitude);
    }

    [Fact]
    public async Task Values_outside_the_schema_range_in_a_file_are_kept_and_reported_once_per_value()
    {
        var record = Concat([12], North475, East85, Int32(int.MinValue), [255]);
        var (set, _) = await LoadAsync(Lsg("""<PNT A="" C="" D="" E="" F="" J="PNT00001"/>"""), ("PNT00001.BIN", Concat(record, record)));
        var point = set.TaskData.Partfields[0].LineStrings[0].Points[0];

        var points = await set.ReadPointFileAsync(point, Ct);

        Assert.Equal(2, points.Count);
        Assert.Equal(((IsoPointType)12, (long)int.MinValue, (byte)255), (points[0].Type!.Value, points[0].Height!.Value, points[0].Colour!.Value));
        Assert.Equal(3, points.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.PointFileValueOutOfRange));
        Assert.All(points.Diagnostics, d => Assert.Contains("2 points", d.Message, StringComparison.Ordinal));
        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, points));
    }

    [Fact]
    public async Task An_empty_value_of_a_version_4_attribute_is_reported_once_when_written_as_version_3()
    {
        var (set, _) = await LoadAsync(Root3 + """<PFD A="PFD1" C="F" D="1"><PNT A="1" C="1" D="1" H=""/></PFD></ISO11783_TaskData>""");

        var save = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Single(save.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion);
    }

    [Fact]
    public async Task A_point_in_a_new_line_string_can_get_a_file_and_get_it_again_before_it_is_added()
    {
        var (set, _) = NewSet();
        var lineString = new IsoLineString { Type = IsoLineStringType.Fence };
        var point = new IsoPoint { Type = IsoPointType.Flag };
        lineString.Points.Add(point);

        set.SetPointFile(point, [new PointRecord(1, 1)]);
        set.SetPointFile(point, [new PointRecord(1, 1), new PointRecord(2, 2)]);
        set.TaskData.Partfields[0].LineStrings.Add(lineString);

        Assert.Equal(("PNT00001", 32u), (point.FileName, point.FileLength));
        _ = Assert.Single(set.Files, f => f.Name.EndsWith(".BIN", StringComparison.Ordinal));
        Assert.Equal(2, (await set.ReadPointsAsync(lineString.Points, Ct)).Count);
    }

    [Fact]
    public async Task Values_a_point_file_holds_change_only_with_the_file()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" E="" J="PNT00001"/>"""), ("PNT00001.BIN", Concat(North475, East85, Int32(5))));
        var point = set.TaskData.Partfields[0].LineStrings[0].Points[0];

        point.Height = null;
        var refused = Assert.Throws<InvalidOperationException>(() => point.Height = 410_000);
        point.Designator = "Gate";

        Assert.Equal(PointFileFields.Latitude | PointFileFields.Longitude | PointFileFields.Height, point.FileFields);
        Assert.Contains("SetPointFile", refused.Message, StringComparison.Ordinal);
        var records = await set.ReadPointFileAsync(point, Ct);
        set.SetPointFile(point, records.Select(r => r with { Height = null }));
        Assert.Equal(PointFileFields.Latitude | PointFileFields.Longitude, point.FileFields);
        point.Height = 410_000;
        Assert.Equal(410_000L, Assert.Single(await set.ReadPointsAsync(set.TaskData.Partfields[0].LineStrings[0].Points, Ct)).Height);

        point.FileName = null;
        Assert.Equal(PointFileFields.None, point.FileFields);
        point.Latitude = 47.5;
        Assert.False(point.IsEmpty("C"));
    }

    [Fact]
    public async Task An_ordinary_point_becomes_a_point_file()
    {
        var (set, lineString) = NewSet();
        var point = new IsoPoint { Type = IsoPointType.Flag, Latitude = 1, Longitude = 2, Height = 7 };
        lineString.Points.Add(point);

        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(47.5, 8.5) { Height = 1 }]));
        set.SetPointFile(point, [new PointRecord(47.5, 8.5)]);

        Assert.Equal((null, null, 7L), (point.Latitude, point.Longitude, point.Height));
        Assert.True(point.IsEmpty("C") && point.IsEmpty("D"));
        Assert.Equal((47.5, 8.5, 7L), Assert.Single(await set.ReadPointsAsync(lineString.Points, Ct)) is var p ? (p.Latitude, p.Longitude, p.Height!.Value) : default);
    }

    [Fact]
    public async Task A_point_file_needs_a_type_from_the_records_or_the_point()
    {
        var (set, lineString) = NewSet();
        var point = new IsoPoint();
        lineString.Points.Add(point);

        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, 1)]));
        Assert.Null(point.FileName);
        set.SetPointFile(point, [new PointRecord(1, 1) { Type = IsoPointType.Flag }]);
        Assert.True(point.IsEmpty("A"));

        // Moving the type out of the file: the records drop it, then the point gets one shared by all points.
        set.SetPointFile(point, [new PointRecord(1, 1)]);
        Assert.False(point.IsEmpty("A"));
        point.Type = IsoPointType.Obstacle;
        Assert.Equal(IsoPointType.Obstacle, Assert.Single(await set.ReadPointsAsync(lineString.Points, Ct)).Type);
    }

    [Fact]
    public async Task A_point_without_a_file_and_with_an_empty_type_needs_a_type()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="" C="1" D="1"/>"""));
        var point = set.TaskData.Partfields[0].LineStrings[0].Points[0];

        _ = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(1, 1)]));
        Assert.Equal((false, true), (point.IsPointFile, point.IsEmpty("A")));
    }

    [Fact]
    public async Task Indexes_and_sources_refer_to_the_points_read()
    {
        var record = Concat([12], North475, East85);
        var xml = Lsg("""<PNT A="2" C="1" D="1"/><PNT A="2" C="" D="1"/><PNT A="" C="" D="" J="PNT00001"/><PNT A="2" C="" D="" J="PNT00002"/>""");
        var (set, _) = await LoadAsync(xml, ("PNT00001.BIN", Concat(Record(2, 1, 1), record)), ("PNT00002.BIN", Concat(North475, East85, [1, 2, 3])));
        var lineString = set.TaskData.Partfields[0].LineStrings[0];

        var points = await set.ReadPointsAsync(lineString.Points, Ct);

        Assert.Equal(4, points.Count);
        Assert.Equal([0, 2, 2, 3], Enumerable.Range(0, 4).Select(i => lineString.Points.IndexOf(points.SourceOf(i))));
        var outside = Assert.Single(points.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileValueOutOfRange);
        Assert.EndsWith("index 2 of the points read", outside.Message, StringComparison.Ordinal);
        Assert.Single(points.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointWithoutPosition);
        Assert.Single(points.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileTruncated);
    }

    [Fact]
    public async Task Every_value_a_point_file_holds_is_guarded_and_kept_by_a_copy()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="" C="" D="" H="" I="" J="PNT00001"/>"""), ("PNT00001.BIN", Concat([2], North475, East85, UInt16(1), UInt16(2))));
        var point = set.TaskData.Partfields[0].LineStrings[0].Points[0];

        _ = Assert.Throws<InvalidOperationException>(() => point.Type = IsoPointType.Flag);
        _ = Assert.Throws<InvalidOperationException>(() => point.HorizontalAccuracy = 1);
        _ = Assert.Throws<InvalidOperationException>(() => point.VerticalAccuracy = 1);
        point.Type = null;
        var copy = (IsoPoint)point.DeepClone();
        set.TaskData.Partfields[0].LineStrings[0].Points.Add(copy);

        Assert.Equal(point.FileFields, copy.FileFields);
        Assert.Equal(PointFileFields.Type | PointFileFields.Latitude | PointFileFields.Longitude | PointFileFields.HorizontalAccuracy | PointFileFields.VerticalAccuracy, copy.FileFields);
        _ = Assert.Throws<InvalidOperationException>(() => set.SetPointFile(copy, [new PointRecord(1, 1) { Type = IsoPointType.Flag }]));
    }

    [Fact]
    public void A_new_file_takes_the_next_free_name()
    {
        var (set, lineString) = NewSet();
        set.Files.Set("PNT00001.BIN", [1]);
        var first = new IsoPoint { Type = IsoPointType.Flag };
        var second = new IsoPoint { Type = IsoPointType.Flag };
        lineString.Points.Add(first);
        lineString.Points.Add(second);

        set.SetPointFile(first, [new PointRecord(1, 1)]);
        set.SetPointFile(second, [new PointRecord(1, 1)]);

        Assert.Equal(("PNT00002", "PNT00003"), (first.FileName, second.FileName));
    }

    [Fact]
    public void Invalid_records_name_the_records_parameter()
    {
        var (set, lineString) = NewSet();
        var point = new IsoPoint { Type = IsoPointType.Flag };
        lineString.Points.Add(point);

        var exception = Assert.Throws<ArgumentException>(() => set.SetPointFile(point, [new PointRecord(91, 1)]));

        Assert.Equal("records", exception.ParamName);
    }

    [Fact]
    public void Accuracies_round_to_whole_millimetres_exactly()
    {
        Assert.Equal(2, PointFileFormat.ToMillimetres(0.0024999999999999996));
        Assert.Equal(3, PointFileFormat.ToMillimetres(0.0025));
        Assert.Equal(65000, PointFileFormat.ToMillimetres(65));
    }

    [Theory]
    [InlineData(475_000_000_000_000_000L, 47.5)]
    [InlineData(-85_000_000_000_000_000L, -8.5)]
    [InlineData(1L, 1e-16)]
    [InlineData(1_800_000_000_000_000_000L, 180.0)]
    [InlineData(0L, 0.0)]
    public void Fixed_point_values_convert_exactly(long units, double degrees)
    {
        Assert.Equal(degrees, PointFileFormat.FromFixedPoint(units));
        Assert.Equal(units, PointFileFormat.ToFixedPoint(degrees));
    }

    [Fact]
    public void Fixed_point_values_round_to_the_nearest_double()
    {
        var random = new Random(11);
        for (var i = 0; i < 20_000; i++)
        {
            var units = (long)((random.NextDouble() * 3.6e18) - 1.8e18) + random.Next(-1000, 1000);
            var degrees = PointFileFormat.FromFixedPoint(units);

            // The nearest double to units × 10^-16: no neighbouring double is closer.
            var error = Math.Abs((decimal)PointFileFormat.ToFixedPoint(degrees) - units);
            Assert.True(error <= Ulp(degrees) * 1e16m / 2 + 1, units.ToString(CultureInfo.InvariantCulture));
#if NET
            Assert.Equal(double.Parse(Decimal(units), CultureInfo.InvariantCulture), degrees);
#endif
        }
    }

    private static decimal Ulp(double value) => (decimal)(BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(Math.Abs(value)) + 1) - Math.Abs(value));

    private static string Decimal(long units) => (units / 1e16m).ToString(CultureInfo.InvariantCulture);

    private static string Lsg(string points) =>
        Root4 + $"""<PFD A="PFD1" C="F" D="1"><LSG A="1">{points}</LSG></PFD></ISO11783_TaskData>""";

    private static (TaskDataSet Set, IsoLineString LineString) NewSet()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Test";
        set.TaskData.ManagementSoftwareVersion = "1";
        var partfield = new IsoPartfield { Id = IsoId.Parse("PFD1"), Designator = "Field", Area = 1 };
        var lineString = new IsoLineString { Type = IsoLineStringType.PolygonExterior };
        partfield.LineStrings.Add(lineString);
        set.TaskData.Partfields.Add(partfield);
        return (set, lineString);
    }

    [Fact]
    public async Task A_removed_point_keeps_its_file_and_another_point_cannot_take_it()
    {
        var (set, _) = await LoadAsync(Lsg("""<PNT A="2" C="" D="" E="" F="5" J="PNT00001"/>"""), ("PNT00001.BIN", Concat(North475, East85, Int32(300))));
        var lineString = set.TaskData.Partfields[0].LineStrings[0];
        var point = lineString.Points[0];
        lineString.Points.Remove(point);
        var other = new IsoPoint { Type = IsoPointType.Other, FileName = "PNT00001" };

        _ = Assert.Throws<InvalidOperationException>(() => set.SetPointFile(other, [new PointRecord(47.6, 8.6)]));
        set.SetPointFile(point, [new PointRecord(47.6, 8.6), new PointRecord(47.7, 8.7)]);

        Assert.Equal("PNT00001", point.FileName);
        Assert.Equal(2 * 16, set.Files.Find("PNT00001.BIN")!.Length);

        // Once its file is removed, a new point may take the free name, and the old point no longer owns it.
        set.Files.Remove("PNT00001.BIN");
        var next = new IsoPoint { Type = IsoPointType.Other };
        set.SetPointFile(next, [new PointRecord(47.8, 8.8)]);
        Assert.Equal("PNT00001", next.FileName);
        _ = Assert.Throws<InvalidOperationException>(() => set.SetPointFile(point, [new PointRecord(47.6, 8.6)]));
    }

    private static async Task<(TaskDataSet Set, LoadResult Load)> LoadAsync(string xml, params (string Name, byte[] Content)[] files)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(xml));
        foreach (var (name, content) in files)
        {
            store.SetFile(name, content);
        }

        var load = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        return (load.TaskDataSet, load);
    }

    private static async Task<string> SaveXmlAsync(TaskDataSet set)
    {
        var store = new MemoryTaskDataStore();
        _ = await set.SaveAsync(store, cancellationToken: Ct);
        return Encoding.UTF8.GetString(store.GetFile("TASKDATA.XML"));
    }

    private static string Normalize(string xml) =>
        string.Concat(xml.Where(c => !char.IsWhiteSpace(c))).With("<?xmlversion=\"1.0\"encoding=\"utf-8\"?>", string.Empty);

    private static byte[] Record(byte type, double latitude, double longitude) =>
        Concat([type], Int64(PointFileFormat.ToFixedPoint(latitude)), Int64(PointFileFormat.ToFixedPoint(longitude)));

    private static byte[] Int64(long value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Int32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] UInt16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
}
