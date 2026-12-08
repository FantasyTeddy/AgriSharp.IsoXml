using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Every file of a source, with the reason the set could not read it, as storage.md shows it.</summary>
public class SourceListingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_listing_of_the_source_and_the_load_diagnostics_name_every_file()
    {
        var source = new MemoryTaskDataStore();
        source.SetFile("TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
            + """<AFE A="LINKLIST.XML" B="2" C="" D="1"/><XFR A="TSK00001" B="1"/><XFR A="CTR00001" B="1"/></ISO11783_TaskData>"""));
        source.SetFile("TASKDATA/TSK00001.XML", Encoding.UTF8.GetBytes("<XFC/>"));
        source.SetFile("TASKDATA/CTR00001.XML", Encoding.UTF8.GetBytes("<XFC><CTR"));
        source.SetFile("TASKDATA/LINKLIST.XML", Encoding.UTF8.GetBytes("<ISO11783LinkList"));
        source.SetFile("TASKDATA/TLG00001.BIN", [1, 2, 3]);
        source.SetFile("TASKDATA/AUX.BIN", [1]);

        // As storage.md shows it.
        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var notRead = result.Diagnostics
            .Where(d => d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable || d.Descriptor == IsoXmlDiagnostics.LinkListUnreadable)
            .ToLookup(d => d.Location.FilePath);
        var lines = new List<string>();
        foreach (var file in await source.ListFilesAsync(Ct))
        {
            var name = file.Path.Substring(file.Path.LastIndexOf('/') + 1);
            var reason = notRead[file.Path].FirstOrDefault()?.Message ?? result.TaskDataSet.Files.Find(name)?.UnavailableReason;
            lines.Add($"{file.Path}: {file.Length} bytes{(reason is null ? "" : ", not read")}");
        }

        Assert.Equal(
            [
                "TASKDATA/AUX.BIN: 1 bytes, not read",
                "TASKDATA/CTR00001.XML: 9 bytes, not read",
                "TASKDATA/LINKLIST.XML: 17 bytes, not read",
                "TASKDATA/TASKDATA.XML: 256 bytes",
                "TASKDATA/TLG00001.BIN: 3 bytes",
                "TASKDATA/TSK00001.XML: 6 bytes",
            ],
            lines.OrderBy(l => l, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(false, "TASKDATA/TASKDATA.XML", "TASKDATA/")]
    [InlineData(true, "A/TASKDATA.XML", "A/")]
    public async Task The_TASKDATA_XML_that_loading_used_is_found_in_the_listing(bool several, string expected, string expectedFolder)
    {
        var xml = Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><CTR A="CTR1" B="Miller"/></ISO11783_TaskData>""");
        var source = new MemoryTaskDataStore();
        if (several)
        {
            source.SetFile("B/TASKDATA.XML", xml);
            source.SetFile("A/TASKDATA.XML", xml);
        }
        else
        {
            source.SetFile("TASKDATA/TASKDATA.XML", xml);
        }

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var files = await source.ListFilesAsync(Ct);

        // As storage.md shows it.
        var used = result.Diagnostics.FirstOrDefault(d => d.Descriptor == IsoXmlDiagnostics.MultipleTaskDataFiles)?.Location.FilePath
            ?? files.First(f => f.Path.Substring(f.Path.LastIndexOf('/') + 1).Equals("TASKDATA.XML", StringComparison.OrdinalIgnoreCase)).Path;
        var folder = used.Substring(0, used.LastIndexOf('/') + 1);

        Assert.Equal(expected, used);
        Assert.Equal(expectedFolder, folder);
        Assert.Equal(several, result.Diagnostics.Any(d => d.Code == "ISOX5002"));
    }
}
