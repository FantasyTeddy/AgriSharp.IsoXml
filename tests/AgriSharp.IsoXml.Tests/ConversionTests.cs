using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// <see cref="TaskDataSet.ConvertAsync"/> converts a set between versions 3 and 4 in place: it removes what the target
/// version does not define, refuses what would need an interpretation, and changes nothing when refused.
/// </summary>
public sealed class ConversionTests
{
    private const string Root4 =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="2" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Root3 =
        """<ISO11783_TaskData VersionMajor="3" VersionMinor="1" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    // 47.5° and 8.5° in 10^-16 degrees, little-endian.
    private static readonly byte[] North475 = [0x00, 0x80, 0x4f, 0xbc, 0xfb, 0x89, 0x97, 0x06];
    private static readonly byte[] East85 = [0x00, 0x80, 0xe8, 0xb5, 0x0c, 0xfb, 0x2d, 0x01];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<TaskDataSet> Load(string taskData, params (string Name, byte[] Content)[] files)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(taskData + "</ISO11783_TaskData>"));
        foreach (var (name, content) in files)
        {
            store.SetFile(name, content);
        }

        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }

    private static async Task<(SaveResult Result, MemoryTaskDataStore Store)> Save(TaskDataSet set)
    {
        var store = new MemoryTaskDataStore();
        return (await set.SaveAsync(store, cancellationToken: Ct), store);
    }

    private static async Task<string> SavedXml(TaskDataSet set) => Encoding.UTF8.GetString((await Save(set)).Store.GetFile("TASKDATA.XML"));

    private static string[] Codes(IEnumerable<Diagnostic> diagnostics) => diagnostics.Select(d => d.Code).ToArray();

    /// <summary>Saving and checking the converted set report nothing that the version lacks.</summary>
    private static async Task AssertFitsItsVersion(TaskDataSet set)
    {
        string[] versionCodes = ["ISOX1006", "ISOX1009", "ISOX1013"];
        Assert.DoesNotContain((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => versionCodes.Contains(d.Code));
        Assert.DoesNotContain((await Save(set)).Result.Diagnostics, d => versionCodes.Contains(d.Code));
    }

    [Fact]
    public async Task Converting_to_version_3_removes_what_only_version_4_defines()
    {
        var set = await Load(Root4 + """
            <CTP A="CTP1" B="Wheat" C="5"/>
            <PDT A="PDT1" B="Seed" F="1"/>
            <BSN A="BSN1" B="Base" C="47.5" D="8.5" E="400"/>
            <PFD A="PFD1" C="North" D="1000">
              <PLN A="1" E="PLN1"><LSG A="1" F="LSG1"><PNT A="2" C="47.5" D="8.5" G="PNT1"/><PNT A="2" C="47.6" D="8.5"/><PNT A="2" C="47.6" D="8.6"/></LSG></PLN>
              <GGP A="GGP1" B="Guidance"/>
            </PFD>
            """);

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.False(result.HasErrors);
        Assert.All(result.Diagnostics, d => Assert.Equal(IsoXmlDiagnostics.RemovedByConversion, d.Descriptor));
        Assert.Equal(
            [
                "Attribute IsoCropType.ProductGroup (CTP.C) of CTP1 is not defined in ISOXML version 3 and is removed",
                "Attribute IsoLineString.Id (LSG.F) of LSG1 is not defined in ISOXML version 3 and is removed",
                "Attribute IsoPoint.Id (PNT.G) of PNT1 is not defined in ISOXML version 3 and is removed",
                "Attribute IsoPolygon.Id (PLN.E) of PLN1 is not defined in ISOXML version 3 and is removed",
                "Attribute IsoProduct.Type (PDT.F) of PDT1 is not defined in ISOXML version 3 and is removed",
                "Element BSN BSN1 is not defined in ISOXML version 3 and is removed",
                "Element GGP GGP1 is not defined in ISOXML version 3 and is removed",
            ],
            result.Diagnostics.Select(d => d.Message).OrderBy(m => m, StringComparer.Ordinal));
        Assert.Equal((IsoVersion.V3, (byte)3), (set.TaskData.VersionMajor, set.TaskData.VersionMinor));
        Assert.Empty(set.TaskData.BaseStations);
        Assert.Empty(set.TaskData.Partfields[0].GuidanceGroups);
        Assert.Null(set.TaskData.Partfields[0].Polygons[0].Id);
        var xml = await SavedXml(set);
        Assert.Contains("""VersionMajor="3" VersionMinor="3" """, xml, StringComparison.Ordinal);
        Assert.Contains("""<PNT A="2" C="47.5" D="8.5" />""", xml, StringComparison.Ordinal);
        await AssertFitsItsVersion(set);
    }

    [Fact]
    public async Task The_control_source_flag_is_cleared_for_version_3()
    {
        var set = await Load(Root4 + """
            <DVC A="DVC1" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
              <DET A="DET1" B="1" C="1" E="0"><DOR A="10"/></DET>
              <DPD A="10" B="0074" C="5" D="16"/>
            </DVC>
            """);

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        var changed = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.ValueChangedByConversion, changed.Descriptor);
        Assert.Equal(
            "IsoDeviceProcessData.Properties (DPD.C) is DefaultSet, ControlSource (5), which ISOXML version 3 does not fully define; it becomes DefaultSet (1)",
            changed.Message);
        Assert.Equal(IsoProcessDataProperties.DefaultSet, set.TaskData.Devices[0].ProcessData[0].Properties);
        Assert.Contains("""<DPD A="10" B="0074" C="1" D="16" />""", await SavedXml(set), StringComparison.Ordinal);
        await AssertFitsItsVersion(set);
    }

    [Fact]
    public async Task A_value_that_version_3_does_not_define_refuses_the_conversion_and_nothing_changes()
    {
        var set = await Load(Root4 + """<CTP A="CTP1" B="Wheat" C="5"/><TSK A="TSK1" G="5"><TIM A="2026-05-04T08:00:00" D="8"/></TSK>""");
        var before = await SavedXml(set);

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.True(result.HasErrors);
        Assert.Equal(
            [
                "IsoTask.Status (TSK.G) of TSK1 is Template (5), which ISOXML version 3 does not define; set a value it defines, then convert",
                "IsoTime.Type (TIM.D) is PoweredDown (8), which ISOXML version 3 does not define; set a value it defines, then convert",
            ],
            result.Diagnostics.Where(d => d.Descriptor == IsoXmlDiagnostics.ValueNotInTargetVersion).Select(d => d.Message));
        Assert.Contains(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.RemovedByConversion);
        Assert.Equal(IsoVersion.V4, set.TaskData.VersionMajor);
        Assert.Equal(before, await SavedXml(set));
        _ = Assert.Throws<IsoXmlDiagnosticsException>(() => result.ThrowIfErrors());
    }

    [Fact]
    public async Task A_value_that_version_4_no_longer_defines_refuses_the_conversion()
    {
        var set = await Load(Root3 + """<TSK A="TSK1" G="1"><TIM A="2026-05-04T08:00:00" D="3"/></TSK>""");

        var result = await set.ConvertAsync(IsoVersion.V4, cancellationToken: Ct);

        var refused = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.ValueNotInTargetVersion, refused.Descriptor);
        Assert.Contains("Preparation (3)", refused.Message, StringComparison.Ordinal);
        Assert.Equal(IsoVersion.V3, set.TaskData.VersionMajor);
    }

    [Fact]
    public async Task Strict_refuses_a_conversion_that_loses_content_and_nothing_changes()
    {
        var set = await Load(Root4 + """<CTP A="CTP1" B="Wheat" C="5"/>""");
        var before = await SavedXml(set);

        var thrown = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.ConvertAsync(IsoVersion.V3, new ConversionOptions { Strict = true }, Ct));

        Assert.Equal([IsoXmlDiagnostics.RemovedByConversion], thrown.Diagnostics.Select(d => d.Descriptor));
        Assert.Equal(before, await SavedXml(set));
    }

    [Theory]
    [InlineData("5", IsoVersion.V4)]
    [InlineData("2", IsoVersion.V3)]
    public async Task A_set_of_another_version_is_not_converted_and_nothing_changes(string source, IsoVersion target)
    {
        var set = await Load(
            $"""<ISO11783_TaskData VersionMajor="{source}" VersionMinor="2" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><CTP A="CTP1" B="Wheat" C="5"/>""");
        var before = await SavedXml(set);

        var result = await set.ConvertAsync(target, cancellationToken: Ct);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.SourceVersionNotSupported, diagnostic.Descriptor);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            $"The set is version {source} (ISO11783_TaskData.VersionMajor), not 3 or 4, so what converting it to version {(int)target} changes is not known; nothing changed",
            diagnostic.Message);
        Assert.Equal("ISO11783_TaskData", diagnostic.Location.ElementPath);
        Assert.Equal(before, await SavedXml(set));

        var thrown = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.ConvertAsync(target, new ConversionOptions { Strict = true }, Ct));
        Assert.Equal([IsoXmlDiagnostics.SourceVersionNotSupported], thrown.Diagnostics.Select(d => d.Descriptor));
        Assert.Equal([diagnostic.ToString()], (await set.PreviewConversionAsync(target, Ct)).Diagnostics.Select(d => d.ToString()));
    }

    [Fact]
    public async Task Strict_allows_a_conversion_that_only_reports_information()
    {
        var set = await Load(Root3 + """<CTR A="CTR1" B="Miller"/>""");

        var result = await set.ConvertAsync(IsoVersion.V4, new ConversionOptions { Strict = true }, Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal((IsoVersion.V4, (byte)3), (set.TaskData.VersionMajor, set.TaskData.VersionMinor));
    }

    [Fact]
    public async Task Converting_to_the_sets_own_version_changes_nothing()
    {
        var set = await Load(Root4 + """<CTR A="CTR1" B="Miller"/>""");

        var result = await set.ConvertAsync(IsoVersion.V4, cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal((byte)2, set.TaskData.VersionMinor);
    }

    [Fact]
    public async Task Only_versions_3_and_4_are_targets()
    {
        var set = await Load(Root4);

        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => set.ConvertAsync((IsoVersion)2, cancellationToken: Ct));
    }

    [Fact]
    public async Task The_points_of_a_point_file_are_written_into_the_task_data_for_version_3()
    {
        var file = North475.Concat(East85).Concat(North475).Concat(East85).ToArray();
        var set = await Load(
            Root4 + """<PFD A="PFD1" C="North" D="1000"><PLN A="1"><LSG A="1"><PNT A="2" C="47.1" D="8.1"/><PNT A="2" B="Edge" C="" D="" J="PNT00001"/><PNT A="2" C="47.2" D="8.2"/></LSG></PLN></PFD>""",
            ("PNT00001.BIN", file));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        var inlined = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.PointFileInlined, inlined.Descriptor);
        Assert.Equal("The 2 points of the point file 'PNT00001.BIN' are written into the task data, as ISOXML version 3 has no point files", inlined.Message);
        var points = set.TaskData.Partfields[0].Polygons[0].LineStrings[0].Points;
        Assert.Equal([47.1, 47.5, 47.5, 47.2], points.Select(p => p.Latitude ?? 0));
        Assert.All(points.Skip(1).Take(2), p => Assert.Equal(("Edge", IsoPointType.Other), (p.Designator, p.Type)));
        Assert.Null(set.Files.Find("PNT00001.BIN"));
        var (_, store) = await Save(set);
        Assert.DoesNotContain("PNT00001.BIN", store.Paths);
        await AssertFitsItsVersion(set);
    }

    [Fact]
    public async Task A_point_file_with_a_type_version_3_does_not_define_refuses_the_conversion()
    {
        var set = await Load(
            Root4 + """<PFD A="PFD1" C="North" D="1000"><PNT A="5" C="" D="" J="PNT00001"/></PFD>""",
            ("PNT00001.BIN", North475.Concat(East85).ToArray()));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            [
                "PNT cannot be converted to ISOXML version 3: its point file 'PNT00001.BIN' holds points of type Obstacle (5), which version 3 does not define; replace it with points of a type it defines, or remove it",
            ],
            result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message));
        Assert.NotNull(set.Files.Find("PNT00001.BIN"));
        Assert.True(set.TaskData.Partfields[0].Points[0].IsPointFile);
    }

    [Fact]
    public async Task An_attached_file_is_removed_with_its_file()
    {
        var set = await Load(Root4 + """<AFE A="ABCDEFGH.BIN" B="1" C="" D="5"/>""", ("ABCDEFGH.BIN", [1, 2, 3]));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            ["Element AFE 'ABCDEFGH.BIN', with its file, is not defined in ISOXML version 3 and is removed"],
            result.Diagnostics.Select(d => d.Message));
        Assert.Empty(set.TaskData.AttachedFiles);
        Assert.Null(set.Files.Find("ABCDEFGH.BIN"));
        await AssertFitsItsVersion(set);
    }

    [Fact]
    public async Task The_link_list_is_removed_with_the_attached_file_that_announces_it()
    {
        var linkList = """
            <ISO11783LinkList VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">
              <LGP A="LGP1" B="1"><LNK A="CTR1" B="{c4a92dc2-1e83-4e82-ab0b-8c108ba733af}"/></LGP>
            </ISO11783LinkList>
            """;
        var set = await Load(
            Root4 + """<AFE A="LINKLIST.XML" B="2" C="" D="1"/><CTR A="CTR1" B="Miller"/>""", ("LINKLIST.XML", Encoding.UTF8.GetBytes(linkList)));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(["The link list 'LINKLIST.XML' is not defined in ISOXML version 3 and is removed"], result.Diagnostics.Select(d => d.Message));
        Assert.Null(set.LinkList);
        Assert.Empty(set.TaskData.AttachedFiles);
        var (_, store) = await Save(set);
        Assert.DoesNotContain("LINKLIST.XML", store.Paths);
        await AssertFitsItsVersion(set);
    }

    [Fact]
    public async Task A_link_list_that_cannot_be_read_is_removed_with_the_attached_file_that_announces_it()
    {
        var set = await Load(Root4 + """<AFE A="LINKLIST.XML" B="2" C="" D="1"/>""", ("LINKLIST.XML", Encoding.UTF8.GetBytes("not XML")));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(["The link list 'LINKLIST.XML' is not defined in ISOXML version 3 and is removed"], result.Diagnostics.Select(d => d.Message));
        Assert.Empty(set.TaskData.AttachedFiles);
        var (_, store) = await Save(set);
        Assert.DoesNotContain("LINKLIST.XML", store.Paths);
    }

    [Fact]
    public async Task Content_that_needs_an_interpretation_refuses_the_conversion()
    {
        var set = await Load(Root4 + """
            <DVC A="DVC1" D="A00084000E2A9B12" F="3130303030303030" G="FF656E00000000"><DET A="DET1" B="1" C="1" E="0"/></DVC>
            <WKR A="WKR1" B="Miller"/>
            <TSK A="TSK1" G="1"><WAN A="WKR1"><ASP A="2026-05-04T08:00:00" D="4"><PTN A="47.5" B="8.5"/><PTN A="47.6" B="8.6"/></ASP></WAN></TSK>
            """);

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            [
                "DVC DVC1 cannot be converted to ISOXML version 3: IsoDevice.StructureLabel (DVC.F) has 8 bytes; version 3 allows exactly 7",
                "ASP cannot be converted to ISOXML version 3: it has 2 PTN elements; version 3 allows 0 to 1",
            ],
            result.Diagnostics.Where(d => d.Descriptor == IsoXmlDiagnostics.CannotBeConverted).Select(d => d.Message));
        Assert.Equal(IsoVersion.V4, set.TaskData.VersionMajor);
    }

    [Fact]
    public async Task Converting_to_version_4_rounds_coordinates_with_more_than_9_fraction_digits()
    {
        var set = await Load(Root3 + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="47.12345678901" D="8.1234567890" E="400"/><PNT A="2" C="47.5" D="8.5"/></PFD>""");

        var result = await set.ConvertAsync(IsoVersion.V4, cancellationToken: Ct);

        var rounded = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.CoordinatesRounded, rounded.Descriptor);
        Assert.Equal("2 coordinates with more than 9 fraction digits are rounded to 9, as ISOXML version 4 allows", rounded.Message);
        Assert.Contains("""<PNT A="2" C="47.123456789" D="8.123456789" E="400" />""", await SavedXml(set), StringComparison.Ordinal);
        await AssertFitsItsVersion(set);
    }

    [Fact]
    public async Task A_removed_guidance_group_takes_its_point_files_with_it()
    {
        var set = await Load(
            Root4 + """<PFD A="PFD1" C="North" D="1000"><GGP A="GGP1" B="Guidance"><GPN A="GPN1" C="1"><LSG A="5"><PNT A="6" C="" D="" J="PNT00001"/></LSG></GPN></GGP></PFD>""",
            ("PNT00001.BIN", North475.Concat(East85).ToArray()));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            ["Element GGP GGP1, with the point file 'PNT00001.BIN', is not defined in ISOXML version 3 and is removed"],
            result.Diagnostics.Select(d => d.Message));
        Assert.Null(set.Files.Find("PNT00001.BIN"));
        var (_, store) = await Save(set);
        Assert.DoesNotContain("PNT00001.BIN", store.Paths);
    }

    [Fact]
    public async Task What_the_point_naming_a_point_file_holds_besides_its_points_is_reported_as_removed()
    {
        var xml = Root4 + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="" D="" G="PNT7" J="PNT00001" Z="x"/></PFD>""";
        var file = ("PNT00001.BIN", North475.Concat(East85).ToArray());
        var set = await Load(xml, file);
        var strict = await Load(xml, file);

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            [
                "Attribute IsoPoint.Id (PNT.G) of PNT7 is not defined in ISOXML version 3 and is removed",
                "Unknown content of PNT PNT7 is not defined in ISOXML version 3 and is removed",
                "The point of the point file 'PNT00001.BIN' are written into the task data, as ISOXML version 3 has no point files",
            ],
            result.Diagnostics.Select(d => d.Message));
        _ = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => strict.ConvertAsync(IsoVersion.V3, new ConversionOptions { Strict = true }, Ct));
    }

    [Fact]
    public async Task A_list_with_an_unreadable_point_file_is_refused_once()
    {
        var set = await Load(
            Root4 + """<PFD A="PFD1" C="North" D="1000"><PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00001"/><PNT A="2" C="" D="" J="PNT00002"/></LSG></PLN></PFD>""",
            ("PNT00001.BIN", North475.Concat(East85).ToArray()));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        var refused = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.CannotBeConverted, refused.Descriptor);
        Assert.Contains("PNT00002.BIN", refused.Message, StringComparison.Ordinal);
        Assert.NotNull(set.Files.Find("PNT00001.BIN"));
    }

    [Fact]
    public async Task An_external_file_that_cannot_be_read_refuses_the_conversion()
    {
        var set = await Load(Root4 + """<XFR A="CTR00001" B="1"/>""");

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            ["The external file 'CTR00001.XML' cannot be converted to ISOXML version 3: it cannot be read, so its elements cannot be converted"],
            result.Diagnostics.Select(d => d.Message));
        Assert.Equal(IsoVersion.V4, set.TaskData.VersionMajor);
    }

    [Fact]
    public async Task Strict_refuses_a_conversion_with_errors_by_throwing()
    {
        var set = await Load(Root4 + """<TSK A="TSK1" G="5"/>""");

        var thrown = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.ConvertAsync(IsoVersion.V3, new ConversionOptions { Strict = true }, Ct));

        Assert.Equal([IsoXmlDiagnostics.ValueNotInTargetVersion], thrown.Diagnostics.Select(d => d.Descriptor));
        Assert.Equal(IsoVersion.V4, set.TaskData.VersionMajor);
    }

    [Fact]
    public async Task A_coordinate_that_could_not_be_read_is_not_rounded()
    {
        var set = await Load(Root3 + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="47.12345678901x" D="8.5"/></PFD>""");

        var result = await set.ConvertAsync(IsoVersion.V4, cancellationToken: Ct);

        Assert.DoesNotContain(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.CoordinatesRounded);
        Assert.Contains("""C="47.12345678901x" """, await SavedXml(set), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repeated_changes_are_reported_once_with_their_number_and_refusals_for_each_element()
    {
        var set = await Load(Root4 + """
            <PFD A="PFD1" C="North" D="1000"><PNT A="2" C="47.1" D="8.1" G="PNT1"/><PNT A="2" C="47.2" D="8.2" G="PNT2"/><PNT A="2" C="47.3" D="8.3" G="PNT3"/></PFD>
            <PFD A="PFD2" C="South" D="1000"><PNT A="2" C="47.4" D="8.4" G="PNT4"/></PFD>
            <TSK A="TSK1" G="5"/><TSK A="TSK2" G="5"/>
            """);

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        var removed = Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.RemovedByConversion);
        Assert.Equal("Attribute IsoPoint.Id (PNT.G) of 4 elements is not defined in ISOXML version 3 and is removed", removed.Message);
        Assert.Equal("ISO11783_TaskData/PFD[0]/PNT[0]", removed.Location.ElementPath);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.ValueNotInTargetVersion));
    }

    [Fact]
    public async Task Repeated_element_removals_and_point_files_are_counted()
    {
        var guidance = """<GGP A="GGP{0}"><GPN A="GPN{0}" C="1"><LSG A="5"><PNT A="6" C="" D="" J="PNT0000{0}"/></LSG></GPN></GGP>""";
        var set = await Load(
            Root4 + "<PFD A=\"PFD1\" C=\"North\" D=\"1000\">" + string.Format(System.Globalization.CultureInfo.InvariantCulture, guidance, 1)
                + string.Format(System.Globalization.CultureInfo.InvariantCulture, guidance, 2) + """<GGP A="GGP3"/>"""
                + """<PLN A="1"><LSG A="1"><PNT A="2" C="" D="" J="PNT00003"/><PNT A="2" C="" D="" J="PNT00004"/></LSG></PLN></PFD>""",
            ("PNT00001.BIN", North475.Concat(East85).ToArray()),
            ("PNT00002.BIN", North475.Concat(East85).ToArray()),
            ("PNT00003.BIN", North475.Concat(East85).ToArray()),
            ("PNT00004.BIN", North475.Concat(East85).Concat(North475).Concat(East85).ToArray()));

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            [
                "The 3 points of 2 point files are written into the task data, as ISOXML version 3 has no point files",
                "Element GGP (2 times, with its point files) is not defined in ISOXML version 3 and is removed",
                "Element GGP GGP3 is not defined in ISOXML version 3 and is removed",
            ],
            result.Diagnostics.Select(d => d.Message));
        Assert.Empty(set.Files);
    }

    [Fact]
    public async Task Flag_changes_are_counted_per_value()
    {
        var set = await Load(Root4 + """
            <DVC A="DVC1" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
              <DET A="DET1" B="1" C="1" E="0"><DOR A="10"/></DET>
              <DPD A="10" B="0074" C="5" D="16"/><DPD A="11" B="0075" C="5" D="16"/><DPD A="12" B="0076" C="6" D="16"/>
            </DVC>
            """);

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Equal(
            [
                "IsoDeviceProcessData.Properties (DPD.C) of 2 elements is DefaultSet, ControlSource (5), which ISOXML version 3 does not fully define; it becomes DefaultSet (1)",
                "IsoDeviceProcessData.Properties (DPD.C) is Settable, ControlSource (6), which ISOXML version 3 does not fully define; it becomes Settable (2)",
            ],
            result.Diagnostics.Select(d => d.Message));
    }

    [Fact]
    public async Task Strict_reports_grouped_changes()
    {
        var set = await Load(Root4 + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="47.1" D="8.1" G="PNT1"/><PNT A="2" C="47.2" D="8.2" G="PNT2"/></PFD>""");

        var thrown = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.ConvertAsync(IsoVersion.V3, new ConversionOptions { Strict = true }, Ct));

        Assert.Equal(["Attribute IsoPoint.Id (PNT.G) of 2 elements is not defined in ISOXML version 3 and is removed"], thrown.Diagnostics.Select(d => d.Message));
    }

    [Fact]
    public async Task A_set_converted_to_version_3_and_back_fits_version_4()
    {
        var set = await Load(Root4 + """<CTR A="CTR1" B="Miller"/><TSK A="TSK1" C="CTR1" G="1"/>""");

        _ = (await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct)).ThrowIfErrors();
        var result = (await set.ConvertAsync(IsoVersion.V4, cancellationToken: Ct)).ThrowIfErrors();

        Assert.Empty(result.Diagnostics);
        Assert.Equal((IsoVersion.V4, (byte)3), (set.TaskData.VersionMajor, set.TaskData.VersionMinor));
        await AssertFitsItsVersion(set);
    }

    // ---- Preview ----------------------------------------------------------------------------

    [Theory]
    [InlineData(IsoVersion.V3)]
    [InlineData(IsoVersion.V4)]
    public async Task A_preview_reports_what_converting_reports_and_changes_nothing(IsoVersion version)
    {
        var linkList = """<ISO11783LinkList VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><LGP A="LGP1" B="1"><LNK A="CTR1" B="{c4a92dc2-1e83-4e82-ab0b-8c108ba733af}"/></LGP></ISO11783LinkList>""";
        var set = version == IsoVersion.V3
            ? await Load(
                Root4 + """<AFE A="LINKLIST.XML" B="2" C="" D="1"/><CTR A="CTR1" B="Miller"/><PFD A="PFD1" C="North" D="1000"><PLN A="1"><LSG A="1"><PNT A="2" C="47.1" D="8.1"/><PNT A="2" C="" D="" J="PNT00001"/></LSG></PLN></PFD>""",
                ("LINKLIST.XML", Encoding.UTF8.GetBytes(linkList)),
                ("PNT00001.BIN", North475.Concat(East85).ToArray()))
            : await Load(Root3 + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="47.12345678901" D="8.1234567890" E="400"/></PFD>""");
        var before = await Files(set);

        var preview = await set.PreviewConversionAsync(version, Ct);

        Assert.NotEmpty(preview.Diagnostics);
        Assert.Equal(before, await Files(set));
        var result = await set.ConvertAsync(version, cancellationToken: Ct);
        Assert.Equal(preview.Diagnostics.Select(d => d.ToString()), result.Diagnostics.Select(d => d.ToString()));
        Assert.Equal(version, set.TaskData.VersionMajor);
    }

    [Fact]
    public async Task A_preview_of_a_refused_conversion_reports_the_refusal_and_what_else_would_change()
    {
        var set = await Load(Root4 + """<CTP A="CTP1" B="Wheat" C="5"/><TSK A="TSK1" G="5"/>""");
        var before = await Files(set);

        var preview = await set.PreviewConversionAsync(IsoVersion.V3, Ct);

        Assert.True(preview.HasErrors);
        Assert.Contains(preview.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);
        Assert.Equal(before, await Files(set));
        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);
        Assert.Equal(preview.Diagnostics.Select(d => d.ToString()), result.Diagnostics.Select(d => d.ToString()));
        Assert.Equal(before, await Files(set));
    }

    [Fact]
    public async Task A_preview_reports_what_Strict_refuses_instead_of_throwing()
    {
        var set = await Load(Root4 + """<CTP A="CTP1" B="Wheat" C="5"/>""");

        var preview = await set.PreviewConversionAsync(IsoVersion.V3, Ct);

        var thrown = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.ConvertAsync(IsoVersion.V3, new ConversionOptions { Strict = true }, Ct));
        Assert.NotEmpty(preview.Diagnostics);
        Assert.Equal(preview.Diagnostics.Select(d => d.ToString()), thrown.Diagnostics.Select(d => d.ToString()));
    }

    [Fact]
    public async Task A_preview_to_the_sets_own_version_reports_nothing() =>
        Assert.Empty((await (await Load(Root4 + """<CTR A="CTR1" B="Miller"/>""")).PreviewConversionAsync(IsoVersion.V4, Ct)).Diagnostics);

    /// <summary>Every file the set saves, by name, with its content in Base64.</summary>
    private static async Task<string[]> Files(TaskDataSet set)
    {
        var (_, store) = await Save(set);
        return [.. store.Paths.OrderBy(p => p, StringComparer.Ordinal).Select(p => p + ": " + Convert.ToBase64String(store.GetFile(p)))];
    }
}
