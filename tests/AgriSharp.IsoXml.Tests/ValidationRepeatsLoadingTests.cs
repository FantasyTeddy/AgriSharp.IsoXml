using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// The other half of the load-only rule: what loading reports and is not load-only, validation of the unchanged set
/// reports again, with the same location and message.
/// </summary>
public sealed class ValidationRepeatsLoadingTests
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string End = "</ISO11783_TaskData>";

    private const string Customer = """<CTR A="CTR1" B="Miller"/>""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The codes loading reports that are not load-only, each with a set that gives it.</summary>
    public static TheoryData<string> Codes =>
    [
        "ISOX1001", "ISOX1002", "ISOX1005", "ISOX1010", "ISOX1011", "ISOX1012", "ISOX1013",
        "ISOX2001", "ISOX2002", "ISOX2003", "ISOX2005", "ISOX2006", "ISOX2007", "ISOX2008", "ISOX2009", "ISOX2010",
        "ISOX5004", "ISOX5006", "ISOX5013", "ISOX5014", "ISOX5015", "ISOX5016", "ISOX5017", "ISOX5018", "ISOX5030",
    ];

    [Theory]
    [MemberData(nameof(Codes))]
    public async Task Validation_repeats_what_loading_reports(string code)
    {
        var loaded = await LoadWith(code);
        static string[] Of(IEnumerable<Diagnostic> diagnostics, string code) =>
            diagnostics.Where(d => d.Code == code).Select(d => $"{d.Location with { Line = null, Column = null }} {d.Message}").ToArray();

        var expected = Of(loaded.Diagnostics, code);
        Assert.NotEmpty(expected);
        Assert.False(loaded.Diagnostics.First(d => d.Code == code).Descriptor.IsLoadOnly);
        var validation = await loaded.TaskDataSet.ValidateAsync(cancellationToken: Ct);
        Assert.Equal(expected, Of(validation.Diagnostics, code));
    }

    [Fact]
    public async Task A_strict_save_refuses_a_value_loading_could_not_read_until_it_is_set()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Utf8(Header + Customer + """<TSK A="TSK1" G="x"/>""" + End));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var refused = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct));
        Assert.Contains(refused.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue);

        set.TaskData.Tasks[0].Status = IsoTaskStatus.Planned;
        var saved = await set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct);
        Assert.DoesNotContain(saved.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue);
    }

    [Fact]
    public async Task A_strict_save_refuses_an_invalid_external_file_name_but_a_single_xml_file_writes_no_reference()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Utf8(Header + Customer + """<XFR A="CUSTOMERS" B="1"/>""" + End));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var refused = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct));
        Assert.Contains(refused.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.InvalidExternalFileName);

        using var xml = new MemoryStream();
        var single = await set.SaveXmlAsync(xml, cancellationToken: Ct);
        Assert.DoesNotContain(single.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.InvalidExternalFileName);
    }

    private static async Task<LoadResult> LoadWith(string code)
    {
        var store = new MemoryTaskDataStore();
        void TaskData(string body) => store.SetFile("TASKDATA.XML", Utf8(Header + body + End));
        string Device(string content) =>
            """<DVC A="DVC1" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">"""
            + """<DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"><DOR A="10"/></DET>""" + content + "</DVC>";
        switch (code)
        {
            case "ISOX1001":
                TaskData(Customer + """<TSK A="TSK1" G="x"/>""");
                break;
            case "ISOX5017":
                TaskData("""<XFR A="CTR00001" B="1"/><XFR A="CTR00001" B="1"/>""");
                store.SetFile("CTR00001.XML", Utf8("<XFC>" + Customer + "</XFC>"));
                break;
            case "ISOX5018":
                TaskData(Customer + """<XFR A="CUSTOMERS" B="1"/>""");
                break;
            case "ISOX1002":
                // Spelled differently from the canonical 9: validation names it as it is kept and written.
                TaskData("""<TSK A="TSK1" G="09"/>""");
                break;
            case "ISOX1005":
                TaskData("""<CTR A="CTR1"/>""");
                break;
            case "ISOX1010":
                TaskData("""<PFD A="PFD1" C="North" D="1"><PNT A="2" C="95" D="7"/></PFD>""");
                break;
            case "ISOX1011":
                TaskData($"""<CTR A="CTR1" B="{new string('M', 40)}"/>""");
                break;
            case "ISOX1012":
                TaskData("""<TSK A="TSK1" G="1"><TLG A="TLG1" C="1"/></TSK>""");
                break;
            case "ISOX1013":
                TaskData("""<PFD A="PFD1" C="North" D="1"><PLN A="1"/></PFD>""");
                break;
            case "ISOX2001":
                TaskData("""<TSK A="TSK1" C="CTR9" G="1"/>""");
                break;
            case "ISOX2002":
                TaskData(Customer + """<CTR A="CTR1" B="Smith"/>""");
                break;
            case "ISOX2003":
                TaskData("""<FRM A="FRM1" B="Farm"/><TSK A="TSK1" C="FRM1" G="1"/>""");
                break;
            case "ISOX2005":
                TaskData(Customer + """<CTR A="CTR01" B="Smith"/>""");
                break;
            case "ISOX2006":
                TaskData(Customer + """<TSK A="TSK1" C="CTR01" G="1"/>""");
                break;
            case "ISOX2007":
                TaskData(Device("""<DPD A="10" B="0074" C="1" D="16"/><DET A="DET2" B="2" C="2" D="Boom" E="1" F="9"/>"""));
                break;
            case "ISOX2008":
                TaskData(Device("""<DPD A="10" B="0074" C="1" D="16"/><DET A="DET2" B="2" C="2" D="Boom" E="1" F="10"/>"""));
                break;
            case "ISOX2009":
                TaskData(Device("""<DPD A="10" B="0074" C="1" D="16"/><DPD A="10" B="0001" C="2" D="8"/>"""));
                break;
            case "ISOX2010":
                TaskData(Device("""<DPD A="10" B="0074" C="1" D="16"/><DET A="DET2" B="2" C="2" D="A" E="1" F="3"/><DET A="DET3" B="3" C="2" D="B" E="2" F="2"/>"""));
                break;
            case "ISOX5004":
                // Detached: a file that is longer than its source declares cannot be read into the set.
                return await TaskDataSet.LoadAsync(
                    new DeclaringSource(Utf8(Header + Customer + End), "TLG00001.BIN", [1, 2, 3], declaredLength: 2), new LoadOptions { Detach = true }, Ct);
            case "ISOX5006":
                var bytes = Utf8(Header + """<CTR A="CTR1" B="Miller X"/>""" + End);
                bytes[Array.IndexOf(bytes, (byte)'X')] = 0xFF;
                store.SetFile("TASKDATA.XML", bytes);
                break;
            case "ISOX5013":
                TaskData("""<TSK A="TSK1" G="1"><TLG A="TLG00001" C="1"/></TSK>""");
                break;
            case "ISOX5014":
                TaskData("""<AFE A="HANDBOOK.PDF" B="2" C="" D="1" F="5"/>""");
                store.SetFile("HANDBOOK.PDF", [1, 2, 3]);
                break;
            case "ISOX5015":
                TaskData("""<XFR A="CTR00001" B="1"/>""");
                break;
            case "ISOX5016":
                TaskData("""<XFR A="CTR00001" B="1"/>""");
                store.SetFile("CTR00001.XML", Utf8("<XFC><CTR A=\"CTR1\" B=\"Miller\"></XFC>"));
                break;
            case "ISOX5030":
                TaskData("""<AFE A="LINKLIST.XML" B="2" C="" D="1"/>""");
                store.SetFile("LINKLIST.XML", Utf8("<ISO11783LinkList"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(code), code, "No case for this code.");
        }

        return await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>A source of TASKDATA.XML and one other file, whose length it declares as given.</summary>
    private sealed class DeclaringSource(byte[] taskData, string name, byte[] content, long declaredLength) : ITaskDataSource
    {
        public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default) =>
            new([new TaskDataFile("TASKDATA.XML", taskData.Length), new TaskDataFile(name, declaredLength)]);

        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
            new(new MemoryStream(path == "TASKDATA.XML" ? taskData : content));
    }
}
