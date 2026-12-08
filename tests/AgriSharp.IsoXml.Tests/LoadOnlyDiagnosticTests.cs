using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>The load-only diagnostics: loading reports them, validation of the loaded set does not repeat them.</summary>
public sealed class LoadOnlyDiagnosticTests : IDisposable
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string End = "</ISO11783_TaskData>";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "isoxml-loadonly-tests-" + Guid.NewGuid().ToString("N"));

    public LoadOnlyDiagnosticTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_load_only_descriptors_are_those_that_only_reading_the_source_finds()
    {
        var flagged = typeof(IsoXmlDiagnostics).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Select(p => (DiagnosticDescriptor)p.GetValue(null)!)
            .Where(d => d.IsLoadOnly)
            .Select(d => d.Id)
            .OrderBy(id => id, StringComparer.Ordinal);

        Assert.Equal(
            ["ISOX1001", "ISOX1003", "ISOX1004", "ISOX5001", "ISOX5002", "ISOX5003", "ISOX5005", "ISOX5007", "ISOX5008", "ISOX5017", "ISOX5018"],
            flagged);
        Assert.False(new DiagnosticDescriptor("APP0001", "T", "M", DiagnosticSeverity.Info, DiagnosticCategory.Semantic).IsLoadOnly);
    }

    [Theory]
    [InlineData("ISOX1001")]
    [InlineData("ISOX1003")]
    [InlineData("ISOX1004")]
    [InlineData("ISOX5001")]
    [InlineData("ISOX5002")]
    [InlineData("ISOX5003")]
    [InlineData("ISOX5005")]
    [InlineData("ISOX5007")]
    [InlineData("ISOX5008")]
    [InlineData("ISOX5017")]
    [InlineData("ISOX5018")]
    public async Task Loading_reports_it_and_validation_does_not(string code)
    {
        var loaded = await LoadWith(code);

        Assert.Contains(loaded.Diagnostics, d => d.Code == code && d.Descriptor.IsLoadOnly);
        var validation = await loaded.TaskDataSet.ValidateAsync(cancellationToken: Ct);
        Assert.DoesNotContain(validation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public async Task One_list_drops_what_was_fixed_and_keeps_what_only_loading_finds()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Utf8(Header + """<CTR A="CTR1" Z="1"/>""" + End));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        Assert.Equal(["ISOX1003", "ISOX1005"], loaded.Diagnostics.Select(d => d.Code));
        loaded.TaskDataSet.TaskData.Customers[0].LastName = "Miller";

        // As working-with-diagnostics.md shows it.
        var validation = await loaded.TaskDataSet.ValidateAsync(cancellationToken: Ct);
        var all = validation.Diagnostics.Concat(loaded.Diagnostics.Where(d => d.Descriptor.IsLoadOnly)).ToList();

        Assert.Equal(["ISOX1003"], all.Select(d => d.Code));
    }

    private async Task<LoadResult> LoadWith(string code)
    {
        if (code == "ISOX5008")
        {
            File.WriteAllText(Path.Combine(_root, "TASKDATA.XML"), Header + """<CTR A="CTR1" B="Miller"/>""" + End);
            File.WriteAllText(Path.Combine(_root, "notes.txt"), "next to it");
            return await TaskDataSet.LoadAsync(Path.Combine(_root, "TASKDATA.XML"), cancellationToken: Ct);
        }

        var store = new MemoryTaskDataStore();
        var options = LoadOptions.Default;
        var customer = """<CTR A="CTR1" B="Miller"/>""";
        switch (code)
        {
            case "ISOX1001":
                store.SetFile("TASKDATA.XML", Utf8(Header + customer + """<TSK A="TSK1" G="x"/>""" + End));
                break;
            case "ISOX1003":
                store.SetFile("TASKDATA.XML", Utf8(Header + """<CTR A="CTR1" B="Miller" Z="1"/>""" + End));
                break;
            case "ISOX1004":
                store.SetFile("TASKDATA.XML", Utf8(Header + """<CTR A="CTR1" B="Miller"><XYZ/></CTR>""" + End));
                break;
            case "ISOX5001":
                store.SetFile("TASKDATA.XML", Utf8("""<?xml version="1.0" encoding="ISO-8859-1"?>""" + Header + customer + End));
                break;
            case "ISOX5007":
                // UTF-8 with one damaged byte: read with the option, it still holds a valid multi-byte sequence.
                var bytes = Utf8(Header + """<CTR A="CTR1" B="Müller X"/>""" + End);
                bytes[Array.IndexOf(bytes, (byte)'X')] = 0xFF;
                store.SetFile("TASKDATA.XML", bytes);
                options = new LoadOptions { Encoding = Encoding.GetEncoding("ISO-8859-1") };
                break;
            case "ISOX5002":
                store.SetFile("A/TASKDATA.XML", Utf8(Header + customer + End));
                store.SetFile("B/TASKDATA.XML", Utf8(Header + customer + End));
                break;
            case "ISOX5003":
                store.SetFile("TASKDATA.XML", Utf8(Header + customer + End));
                store.SetFile("OLD/TLG00001.BIN", [1]);
                break;
            case "ISOX5005":
                store.SetFile("TASKDATA.XML", Utf8(Header + customer + End));
                store.SetFile("TLG00001.BIN", [1]);
                store.SetFile("tlg00001.bin", [2]);
                break;
            case "ISOX5017":
                store.SetFile("TASKDATA.XML", Utf8(Header + """<XFR A="CTR00001" B="1"/><XFR A="CTR00001" B="1"/>""" + End));
                store.SetFile("CTR00001.XML", Utf8("<XFC>" + customer + "</XFC>"));
                break;
            case "ISOX5018":
                store.SetFile("TASKDATA.XML", Utf8(Header + customer + """<XFR A="CUSTOMERS" B="1"/>""" + End));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(code), code, "No case for this code.");
        }

        return await TaskDataSet.LoadAsync(store, options, Ct);
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
}
