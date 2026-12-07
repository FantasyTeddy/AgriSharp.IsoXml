using System.IO;
using System.Text;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Converts a version 4 set to version 3 for an older terminal, and shows what the conversion changes.
/// </summary>
public static class ConvertVersion
{
    // A version 4 set with a base station (BSN), which version 3 does not define.
    private const string TaskData =
        """
        <ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="Sample FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">
          <CTR A="CTR1" B="Miller"/>
          <BSN A="BSN1" B="Hillside RTK" C="47.5" D="8.5" E="430000"/>
        </ISO11783_TaskData>
        """;

    public static async Task RunAsync(TextWriter output)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        var set = (await TaskDataSet.LoadAsync(store)).TaskDataSet;

        // The set is converted in place. Each change that loses content is reported; if anything cannot be converted
        // without guessing, the result has errors and nothing changes. ConversionOptions.Strict throws instead.
        var result = await set.ConvertAsync(IsoVersion.V3);
        foreach (var diagnostic in result.Diagnostics)
        {
            output.WriteLine(diagnostic.Message);
        }

        if (!result.HasErrors)
        {
            var target = new MemoryTaskDataStore();
            await set.SaveAsync(target);
            output.WriteLine($"Saved version {set.TaskData.VersionMajor:D}.{set.TaskData.VersionMinor}");
        }
    }
}
