using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// The schema's restrictions checked on read and on save: value ranges, text lengths, patterns, child counts and
/// undefined enumeration values. They are reported; the values are kept.
/// </summary>
public sealed class StructureCheckTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Root(int version) =>
        $"""<ISO11783_TaskData VersionMajor="{version}" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static string Field(string lineString) =>
        $"""<PFD A="PFD1" C="North field" D="52000"><PLN A="1">{lineString}</PLN></PFD>""";

    private static string Point(int n) => $"""<PNT A="2" C="52.{n}" D="7.5"/>""";

    private static string[] Messages(IEnumerable<Diagnostic> diagnostics, DiagnosticDescriptor descriptor) =>
        diagnostics.Where(d => d.Descriptor == descriptor).Select(d => d.Message).ToArray();

    [Fact]
    public void A_line_string_without_points_is_reported_on_read_and_on_save()
    {
        var xml = Root(4) + Field("""<LSG A="1"/>""") + "</ISO11783_TaskData>";

        var result = TaskDataXml.Read(xml);
        TaskDataXml.WriteToString(result.Root, null, out var written);

        Assert.Equal(["LSG has 0 PNT element(s); ISOXML version 4 allows at least 1"], Messages(result.Diagnostics, IsoXmlDiagnostics.ChildCount));
        Assert.Equal(["LSG has 0 PNT element(s); ISOXML version 4 allows at least 1"], Messages(written, IsoXmlDiagnostics.ChildCount));
        Assert.Empty(Assert.Single(result.Root.Partfields[0].Polygons).LineStrings[0].Points);
    }

    [Fact]
    public void A_polygon_without_line_strings_is_reported()
    {
        var result = TaskDataXml.Read(Root(4) + Field(string.Empty) + "</ISO11783_TaskData>");

        Assert.Equal(["PLN has 0 LSG element(s); ISOXML version 4 allows at least 1"], Messages(result.Diagnostics, IsoXmlDiagnostics.ChildCount));
    }

    [Fact]
    public void Version_3_requires_two_points_in_a_line_string()
    {
        var lineString = """<LSG A="1">""" + Point(1) + "</LSG>";

        var inV3 = TaskDataXml.Read(Root(3) + Field(lineString) + "</ISO11783_TaskData>");
        var inV4 = TaskDataXml.Read(Root(4) + Field(lineString) + "</ISO11783_TaskData>");

        Assert.Equal(["LSG has 1 PNT element(s); ISOXML version 3 allows at least 2"], Messages(inV3.Diagnostics, IsoXmlDiagnostics.ChildCount));
        Assert.Empty(inV4.Diagnostics);
    }

    [Fact]
    public void Writing_version_3_applies_its_child_counts()
    {
        var root = TaskDataXml.Read(Root(4) + Field("""<LSG A="1">""" + Point(1) + "</LSG>") + "</ISO11783_TaskData>").Root;
        root.VersionMajor = IsoVersion.V3;

        TaskDataXml.WriteToString(root, null, out var written);

        Assert.Equal(["LSG has 1 PNT element(s); ISOXML version 3 allows at least 2"], Messages(written, IsoXmlDiagnostics.ChildCount));
    }

    [Theory]
    [InlineData(4, 2, 3)]
    [InlineData(3, 1, 2)]
    public void An_allocation_stamp_holds_a_limited_number_of_positions(int version, int allowed, int count)
    {
        var positions = string.Concat(Enumerable.Range(0, count).Select(i => $"""<PTN A="52.{i}" B="7.5" D="1"/>"""));
        var xml = Root(version)
            + $"""<WKR A="WKR1" B="Miller"/><TSK A="TSK1" G="1"><WAN A="WKR1"><ASP A="2026-05-04T08:00:00" D="4">{positions}</ASP></WAN></TSK>"""
            + "</ISO11783_TaskData>";

        var result = TaskDataXml.Read(xml);

        Assert.Equal(
            [$"ASP has {count} PTN element(s); ISOXML version {version} allows at most {allowed}"],
            Messages(result.Diagnostics, IsoXmlDiagnostics.ChildCount));
        Assert.Equal(count, result.Root.Tasks[0].WorkerAllocations[0].AllocationStamps[0].Positions.Count);
    }

    [Fact]
    public void An_allocation_holds_one_allocation_stamp_at_most()
    {
        var stamp = """<ASP A="2026-05-04T08:00:00" D="4"/>""";
        var xml = Root(4) + $"""<WKR A="WKR1" B="Miller"/><TSK A="TSK1" G="1"><WAN A="WKR1">{stamp}{stamp}</WAN></TSK></ISO11783_TaskData>""";

        var result = TaskDataXml.Read(xml);

        Assert.Equal(["WAN has 2 ASP element(s); ISOXML version 4 allows at most 1"], Messages(result.Diagnostics, IsoXmlDiagnostics.ChildCount));
    }

    [Fact]
    public void A_name_that_does_not_match_the_schema_pattern_is_reported_and_kept()
    {
        var xml = Root(4) + """<TSK A="TSK1" G="1"><TLG A="TLG1" C="1"/></TSK></ISO11783_TaskData>""";

        var result = TaskDataXml.Read(xml);
        TaskDataXml.WriteToString(result.Root, null, out var written);

        var expected = "The value 'TLG1' of IsoTimeLog.FileName (TLG.A) does not match the schema's pattern TLG[0-9][0-9][0-9][0-9][0-9]";
        Assert.Equal([expected], Messages(result.Diagnostics, IsoXmlDiagnostics.PatternMismatch));
        Assert.Equal([expected], Messages(written, IsoXmlDiagnostics.PatternMismatch));
        Assert.Equal("TLG1", result.Root.Tasks[0].TimeLogs[0].FileName);
    }

    [Fact]
    public void A_text_longer_than_the_schema_allows_is_reported_and_kept()
    {
        var name = new string('x', 33);
        var group = new IsoCodedCommentGroup { Designator = name };
        var root = new IsoTaskData { ManagementSoftwareManufacturer = "FMIS", ManagementSoftwareVersion = "1.0" };
        root.CodedCommentGroups.Add(group);

        var output = TaskDataXml.WriteToString(root, null, out var written);
        var read = TaskDataXml.Read(output);

        Assert.Equal(["The value of IsoCodedCommentGroup.Designator (CCG.B) has 33 characters; the schema allows at most 32"], Messages(written, IsoXmlDiagnostics.TextTooLong));
        Assert.Equal(["The value of IsoCodedCommentGroup.Designator (CCG.B) has 33 characters; the schema allows at most 32"], Messages(read.Diagnostics, IsoXmlDiagnostics.TextTooLong));
        Assert.Equal(name, read.Root.CodedCommentGroups[0].Designator);
    }

    [Fact]
    public void Text_length_counts_characters_not_utf16_code_units()
    {
        // 32 characters outside the basic multilingual plane: 64 UTF-16 code units.
        var name = string.Concat(Enumerable.Repeat("\U0001F33E", 32));
        var root = new IsoTaskData { ManagementSoftwareManufacturer = "FMIS", ManagementSoftwareVersion = "1.0" };
        root.CodedCommentGroups.Add(new IsoCodedCommentGroup { Designator = name });

        TaskDataXml.WriteToString(root, null, out var written);
        root.CodedCommentGroups[0].Designator += "🌾";
        TaskDataXml.WriteToString(root, null, out var longer);

        Assert.Empty(Messages(written, IsoXmlDiagnostics.TextTooLong));
        Assert.Equal(["The value of IsoCodedCommentGroup.Designator (CCG.B) has 33 characters; the schema allows at most 32"], Messages(longer, IsoXmlDiagnostics.TextTooLong));
    }

    [Fact]
    public void An_undefined_enumeration_value_set_in_code_is_reported_on_save()
    {
        var root = new IsoTaskData { ManagementSoftwareManufacturer = "FMIS", ManagementSoftwareVersion = "1.0" };
        root.Tasks.Add(new IsoTask { Status = (IsoTaskStatus)9 });

        TaskDataXml.WriteToString(root, null, out var written);

        Assert.Single(written, d => d.Descriptor == IsoXmlDiagnostics.UndefinedEnumValue);
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(4, 0)]
    public async Task An_external_file_is_checked_with_the_version_of_the_task_data(int version, int reported)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root(version) + """<XFR A="PFD00001" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("PFD00001.XML", Encoding.UTF8.GetBytes("<XFC>" + Field("""<LSG A="1">""" + Point(1) + "</LSG>") + "</XFC>"));

        var result = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);

        Assert.Equal(reported, Messages(result.Diagnostics, IsoXmlDiagnostics.ChildCount).Length);
    }

    [Theory]
    [InlineData("""<TLG A="" C="1"/>""", "The value '' of IsoTimeLog.FileName (TLG.A)")]
    [InlineData("""<TLG A="TLG 00001" C="1"/>""", "The value 'TLG 00001' of IsoTimeLog.FileName (TLG.A)")]
    public void Empty_values_and_inner_white_space_do_not_match_a_pattern(string timeLog, string expected)
    {
        var result = TaskDataXml.Read(Root(4) + $"""<TSK A="TSK1" G="1">{timeLog}</TSK></ISO11783_TaskData>""");

        Assert.StartsWith(expected, Assert.Single(Messages(result.Diagnostics, IsoXmlDiagnostics.PatternMismatch)), StringComparison.Ordinal);
    }

    [Fact]
    public void An_identifier_matches_its_pattern_after_collapsing_white_space()
    {
        // TLG.A is an xs:ID, whose white space XSD collapses; PNT.J is an xs:string, whose white space counts.
        var xml = Root(4) + """<TSK A="TSK1" G="1"><TLG A=" TLG00001&#10;" C="1"/></TSK>"""
            + Field("""<LSG A="1"><PNT A="2" C="52" D="7" J="PNT00001&#10;"/></LSG>""") + "</ISO11783_TaskData>";

        var result = TaskDataXml.Read(xml);

        Assert.Equal(
            ["The value 'PNT00001\n' of IsoPoint.FileName (PNT.J) does not match the schema's pattern PNT([0-9]){5}"],
            Messages(result.Diagnostics, IsoXmlDiagnostics.PatternMismatch));
    }

    [Theory]
    [InlineData("A.B", "AxB", true)]
    [InlineData("A.B", "A B", true)]
    [InlineData("A.B", "A\nB", false)]
    [InlineData("A.B", "A\rB", false)]
    [InlineData("A.B", "AxB\n", false)]
    [InlineData("A[.]B", "A.B", true)]
    [InlineData("A[.]B", "AxB", false)]
    [InlineData(@"A\.B", "AxB", false)]
    [InlineData(@"A\.B", "A.B", true)]
    public void A_schema_pattern_matches_the_whole_value_and_its_dot_no_line_break(string pattern, string value, bool matches)
    {
        Assert.Equal(matches, StructureCheck.Compile(pattern).IsMatch(value));
    }

    [Fact]
    public void An_undefined_enumeration_value_is_not_also_reported_as_out_of_range()
    {
        var xml = Root(4) + """<TSK A="TSK1" G="1"><DLT A="0074" B="32"/><DLT A="0075" B="0"/></TSK></ISO11783_TaskData>""";

        var result = TaskDataXml.Read(xml);
        TaskDataXml.WriteToString(result.Root, null, out var written);

        foreach (var diagnostics in new[] { result.Diagnostics, written })
        {
            Assert.Single(diagnostics, d => d.Descriptor == IsoXmlDiagnostics.UndefinedEnumValue);
            Assert.Equal(["The value 0 of IsoDataLogTrigger.TriggerMethods (DLT.B) is out of range; the schema allows 1 to 31"], Messages(diagnostics, IsoXmlDiagnostics.ValueOutOfRange));
        }
    }

    [Fact]
    public void A_decimal_is_checked_on_save_as_it_is_written()
    {
        var root = TaskDataXml.Read(Root(4) + """<TSK A="TSK1" G="1"><TIM A="2026-05-04T08:00:00Z" D="4"><PTN A="52" B="7" D="1"/><PTN A="52" B="7" D="1"/></TIM></TSK></ISO11783_TaskData>""").Root;
        var positions = root.Tasks[0].Times[0].Positions;
        positions[0].Latitude = 90.0000000004;
        positions[1].Latitude = 90.000000001;

        TaskDataXml.WriteToString(root, null, out var written);

        Assert.Equal(["The value 90.000000001 of IsoPosition.Latitude (PTN.A) is out of range; the schema allows -90 to 90"], Messages(written, IsoXmlDiagnostics.ValueOutOfRange));
    }

    [Fact]
    public async Task A_decimal_kept_as_read_is_checked_as_read_by_loading_validation_and_saving()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root(4) + Field("""<LSG A="1"><PNT A="2" C="90.0000000001" D="7.5"/>""" + Point(2) + "</LSG>") + "</ISO11783_TaskData>"));
        const string message = "The value 90.0000000001 of IsoPoint.Latitude (PNT.C) is out of range; the schema allows -90 to 90";

        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var validated = await loaded.TaskDataSet.ValidateAsync(cancellationToken: Ct);
        var target = new MemoryTaskDataStore();
        var saved = await loaded.TaskDataSet.SaveAsync(target, cancellationToken: Ct);
        var normalizedTarget = new MemoryTaskDataStore();
        var normalized = await loaded.TaskDataSet.SaveAsync(normalizedTarget, new SaveOptions { Normalize = true }, Ct);
        var validatedNormalized = await loaded.TaskDataSet.ValidateAsync(new ValidationOptions { Normalize = true }, Ct);

        Assert.Equal([message], Messages(loaded.Diagnostics, IsoXmlDiagnostics.ValueOutOfRange));
        Assert.Equal([message], Messages(validated.Diagnostics, IsoXmlDiagnostics.ValueOutOfRange));
        Assert.Equal([message], Messages(saved.Diagnostics, IsoXmlDiagnostics.ValueOutOfRange));
        Assert.Contains("C=\"90.0000000001\"", Encoding.UTF8.GetString(target.GetFile("TASKDATA.XML")), StringComparison.Ordinal);
        Assert.Empty(Messages(normalized.Diagnostics, IsoXmlDiagnostics.ValueOutOfRange));
        Assert.Empty(Messages(validatedNormalized.Diagnostics, IsoXmlDiagnostics.ValueOutOfRange));
        Assert.Contains("C=\"90\"", Encoding.UTF8.GetString(normalizedTarget.GetFile("TASKDATA.XML")), StringComparison.Ordinal);
    }

    [Fact]
    public void An_attribute_the_written_version_does_not_define_is_not_checked()
    {
        var root = TaskDataXml.Read(Root(4) + Field("""<LSG A="1">""" + Point(1) + Point(2) + "</LSG>") + "</ISO11783_TaskData>").Root;
        root.Partfields[0].Polygons[0].LineStrings[0].Points[0].FileName = "BIN00001";
        root.VersionMajor = IsoVersion.V3;

        TaskDataXml.WriteToString(root, null, out var written);

        Assert.Empty(Messages(written, IsoXmlDiagnostics.PatternMismatch));
        Assert.Contains(written, d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion);
    }
}
