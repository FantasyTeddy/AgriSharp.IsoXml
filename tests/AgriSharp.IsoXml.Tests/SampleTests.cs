#if NET
using System;
using System.IO;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Samples;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Runs every sample so that they cannot silently go out of date.</summary>
public class SampleTests
{
    [Fact]
    public void BuildModelInCode_runs()
    {
        using var output = new StringWriter();
        BuildModelInCode.Run(output);
        Assert.Contains("customer Miller, farm Hillside Farm", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildPrescription_runs()
    {
        using var output = new StringWriter();
        await BuildPrescription.RunAsync(output);
        var text = output.ToString();
        Assert.Contains("TSK1: 34 rows × 39 columns of cells about 10.0 m high over North field", text, StringComparison.Ordinal);
        Assert.Contains("0 save diagnostics", text, StringComparison.Ordinal);
        Assert.Contains("row 0: 1500000 raw = 150 l/ha", text, StringComparison.Ordinal);
        Assert.Contains("row 33: 2000000 raw = 200 l/ha", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomSource_runs()
    {
        using var output = new StringWriter();
        await CustomSource.RunAsync(output);
        Assert.Equal(
            "Customer Miller, files: TLG00001.BIN (1024 bytes)" + Environment.NewLine
                + "Blobs: farm-42/GRD00001.BIN, farm-42/TASKDATA.XML, farm-42/TLG00001.BIN, farm-77/TASKDATA.XML" + Environment.NewLine,
            output.ToString());
    }

    [Fact]
    public async Task CustomTarget_runs()
    {
        using var output = new StringWriter();
        await CustomTarget.RunAsync(output);
        Assert.Equal("Blobs: farm-42/TASKDATA.XML" + Environment.NewLine, output.ToString());
    }

    [Fact]
    public async Task CustomTarget_discards_an_uncommitted_save()
    {
        var container = new System.Collections.Generic.Dictionary<string, byte[]> { ["farm-42/TASKDATA.XML"] = [1] };
        await using (var target = new BlobContainerTarget(container, "farm-42/"))
        {
            using var stream = await target.CreateAsync("TASKDATA.XML", TestContext.Current.CancellationToken);
            stream.WriteByte(2);
        }

        Assert.Equal([1], Assert.Single(container).Value);
    }

    [Fact]
    public async Task LoadAndSave_runs()
    {
        var folder = Path.Combine(Path.GetTempPath(), "isoxml-sample-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var output = new StringWriter();
            await LoadAndSave.RunAsync(folder, output);

            Assert.Equal("Saved Anna Miller with 0 diagnostics" + Environment.NewLine, output.ToString());
            Assert.True(File.Exists(Path.Combine(folder, "TASKDATA", "TASKDATA.XML")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task ConvertVersion_runs()
    {
        using var output = new StringWriter();
        await ConvertVersion.RunAsync(output);
        Assert.Equal(Lines("Element BSN BSN1 is not defined in ISOXML version 3 and is removed", "Saved version 3.3"), output.ToString());
    }

    [Fact]
    public async Task ReadTimeLog_runs()
    {
        using var output = new StringWriter();
        await ReadTimeLog.RunAsync(output);
        Assert.Equal(
            Lines("08:00:00 47.5000 Sprayer: 0.00 ha", "08:00:01 47.5001 Sprayer: 0.12 ha", "08:00:02 47.5002 Sprayer: 0.24 ha", "0 diagnostics"),
            output.ToString());
    }

    [Fact]
    public async Task ReadGrid_runs()
    {
        using var output = new StringWriter();
        await ReadGrid.RunAsync(output);
        Assert.Equal(
            Lines(
                "47.5000 N 8.5000 E: DDI 0001 = 1500000",
                "47.5000 N 8.5002 E: DDI 0001 = 1550000",
                "47.5000 N 8.5004 E: DDI 0001 = 1600000",
                "47.5001 N 8.5000 E: DDI 0001 = 1600000",
                "47.5001 N 8.5002 E: DDI 0001 = 1650000",
                "47.5001 N 8.5004 E: DDI 0001 = 1700000"),
            output.ToString());
    }

    [Fact]
    public async Task DeviceTree_runs()
    {
        using var output = new StringWriter();
        await DeviceTree.RunAsync(output);
        Assert.Equal(
            Lines(
                "Sprayer [Device]: Total area (DDI 0074)",
                "  Boom [Function]: Rate (DDI 0001)",
                "    Section 1 [Section]: Section state (DDI 00A1)",
                "    Section 2 [Section]: Section state (DDI 00A1)",
                "  Tank [Bin]: "),
            output.ToString());
    }

    private static string Lines(params string[] lines) => string.Concat(Array.ConvertAll(lines, l => l + Environment.NewLine));
}
#endif
