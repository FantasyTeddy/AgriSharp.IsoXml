using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Creates a prescription map (a type 2 grid with one application rate per cell), saves it, and reads the rates back
/// with the area of each cell.
/// </summary>
public static class ReadGrid
{
    public static async Task RunAsync(TextWriter output)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Sample FMIS";
        set.TaskData.ManagementSoftwareVersion = "1.0";

        // The template zone's process data variable says what the cells hold: DDI 0x0001, a setpoint volume per area
        // application rate in mm³/m² with a resolution of 0.01 (ISO 11783-11 data dictionary): 1,500,000 is
        // 15,000 mm³/m², or 150 l/ha.
        var task = new IsoTask { Id = new IsoId("TSK", 1), Designator = "Spraying", Status = IsoTaskStatus.Planned };
        var template = new IsoTreatmentZone { Code = 1 };
        template.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(0x0001), Value = 0 });
        task.TreatmentZones.Add(template);
        set.TaskData.Tasks.Add(task);

        // 2 rows by 3 columns of 0.0001° × 0.0002° cells, from the south-west corner at 47.5° N, 8.5° E.
        var grid = new IsoGrid
        {
            MinimumNorthPosition = 47.5,
            MinimumEastPosition = 8.5,
            CellNorthSize = 0.0001,
            CellEastSize = 0.0002,
            MaximumRow = 2,
            MaximumColumn = 3,
            Type = IsoGridType.Type2,
            TreatmentZoneCode = 1,
        };
        var cells = set.CreateValueGridCells(task, grid);
        for (var row = 0; row < cells.Rows; row++)
        {
            for (var column = 0; column < cells.Columns; column++)
            {
                cells.SetValues(row, column, 1_500_000 + (row * 100_000) + (column * 50_000));
            }
        }

        // Adds the grid to the task and names its binary file (GRD00001.BIN).
        set.SetGridCells(cells);
        var store = new MemoryTaskDataStore();
        await set.SaveAsync(store);

        var loaded = (await TaskDataSet.LoadAsync(store)).TaskDataSet;
        var read = await loaded.ReadGridCellsAsync(loaded.TaskData.Tasks[0].Grids[0]);
        for (var row = 0; row < read.Rows; row++)
        {
            for (var column = 0; column < read.Columns; column++)
            {
                var bounds = read.GetBounds(row, column);
                var values = string.Join(", ", read.GetValues(row, column).Select(v => $"DDI {v.Variable.Ddi} = {v.Value}"));
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{bounds.South:F4} N {bounds.West:F4} E: {values}"));
            }
        }
    }
}
