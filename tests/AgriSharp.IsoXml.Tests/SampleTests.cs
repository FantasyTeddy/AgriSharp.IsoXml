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
}
#endif
