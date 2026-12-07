using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Shows a device as the tree its elements form: a sprayer with a boom of two sections and a tank, each with the
/// process data it reports.
/// </summary>
public static class DeviceTree
{
    private const string TaskData =
        """
        <ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="Sample TC" ManagementSoftwareVersion="1.0" DataTransferOrigin="2">
          <DVC A="DVC1" B="Sprayer" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
            <DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"><DOR A="10"/></DET>
            <DET A="DET2" B="2" C="2" D="Boom" E="1" F="1"><DOR A="11"/></DET>
            <DET A="DET3" B="3" C="4" D="Section 1" E="2" F="2"><DOR A="12"/></DET>
            <DET A="DET4" B="4" C="4" D="Section 2" E="3" F="2"><DOR A="12"/></DET>
            <DET A="DET5" B="5" C="3" D="Tank" E="4" F="1"/>
            <DPD A="10" B="0074" C="1" D="16" E="Total area" F="30"/>
            <DPD A="11" B="0001" C="2" D="8" E="Rate"/>
            <DPD A="12" B="00A1" C="0" D="8" E="Section state"/>
            <DVP A="30" B="0" C="0.0001" D="2" E="ha"/>
          </DVC>
        </ISO11783_TaskData>
        """;

    public static async Task RunAsync(TextWriter output)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        var set = (await TaskDataSet.LoadAsync(store)).TaskDataSet;

        // The tree is built from the parent object IDs (DET.F); links that lead nowhere are its diagnostics.
        var tree = set.TaskData.Devices[0].GetElementTree();
        foreach (var root in tree.Roots)
        {
            Write(root, 0);
        }

        void Write(DeviceElementNode node, int depth)
        {
            var processData = string.Join(", ", node.ProcessData.Select(p => $"{p.ProcessData.Designator} (DDI {p.ProcessData.Ddi})"));
            output.WriteLine($"{new string(' ', depth * 2)}{node.Element.Designator} [{node.Element.Type}]: {processData}");
            foreach (var child in node.Children)
            {
                Write(child, depth + 1);
            }
        }
    }
}
