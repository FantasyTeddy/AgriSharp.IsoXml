using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Builds a prescription for a field from start to end: a task on the partfield, a value presentation for the rates,
/// a type 2 grid of 10 m cells laid over the field's boundary, a rate per cell entered as presented, and a save.
/// </summary>
public static class BuildPrescription
{
    public static async Task RunAsync(TextWriter output)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Sample FMIS";
        set.TaskData.ManagementSoftwareVersion = "1.0";

        // A field with its boundary, as it would come from a loaded set.
        var partfield = new IsoPartfield { Id = set.NextId<IsoPartfield>(), Designator = "North field" };
        var outline = new IsoLineString { Type = IsoLineStringType.PolygonExterior };
        var corners = new[] { (55.100, 10.200), (55.100, 10.205), (55.103, 10.206), (55.103, 10.201) };
        foreach (var (latitude, longitude) in corners)
        {
            outline.Points.Add(new IsoPoint { Type = IsoPointType.Other, Latitude = latitude, Longitude = longitude });
        }

        var boundary = new IsoPolygon { Type = IsoPolygonType.PartfieldBoundary };
        boundary.LineStrings.Add(outline);
        partfield.Polygons.Add(boundary);
        set.TaskData.Partfields.Add(partfield);
        var region = await set.ReadRegionAsync(partfield);
        partfield.Area = (uint)Math.Round(GeoMeasure.Area(region));

        // How the rates are presented. DDI 1, a setpoint volume per area application rate, is in mm³/m² with a
        // resolution of 0.01 (ISO 11783-11 data dictionary), so one raw unit is 0.0001 l/ha; ISOv4Plugin presents it
        // the same way. Take the unit and resolution of your own DDIs from the data dictionary.
        var litresPerHectare = new IsoValuePresentation
        {
            Id = set.NextId<IsoValuePresentation>(),
            Offset = 0,
            Scale = 0.0001,
            NumberOfDecimals = 0,
            UnitDesignator = "l/ha",
        };
        set.TaskData.ValuePresentations.Add(litresPerHectare);

        // The task on the field, with the template zone whose variable the cells hold.
        var task = new IsoTask
        {
            Id = set.NextId<IsoTask>(), Designator = "Spraying North field", Status = IsoTaskStatus.Planned,
            Partfield = partfield,
        };
        var template = new IsoTreatmentZone { Code = 1 };
        template.ProcessDataVariables.Add(
            new IsoProcessDataVariable { Ddi = new IsoDdi(0x0001), Value = 0, ValuePresentation = litresPerHectare });
        task.TreatmentZones.Add(template);
        set.TaskData.Tasks.Add(task);

        // A grid of 10 m cells over the field's box.
        var grid = new IsoGrid { Type = IsoGridType.Type2, TreatmentZoneCode = 1 };
        var bounds = region.GetBounds() ?? throw new InvalidOperationException("The field has no boundary.");
        grid.SetLayout(bounds, 10);

        // A rate per cell, as presented: here 150 l/ha in the south rising to 200 l/ha in the north. Cells that lie
        // outside the field's outline get a rate too; what they should hold is the app's choice.
        var cells = set.CreateValueGridCells(task, grid);
        for (var row = 0; row < cells.Rows; row++)
        {
            var rate = 150 + (50.0 * row / Math.Max(1, cells.Rows - 1));
            var raw = litresPerHectare.GetRawValue(rate)
                ?? throw new InvalidOperationException("The rate cannot be stored with this presentation.");
            for (var column = 0; column < cells.Columns; column++)
            {
                cells.SetValues(row, column, raw);
            }
        }

        set.SetGridCells(cells);

        // The grid's cells are a binary file, so save to a folder, a zip file or another store, not a single XML file.
        var store = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(store);

        var middle = grid.MinimumNorthPosition + (grid.MaximumRow * grid.CellNorthSize / 2);
        var metres = grid.CellNorthSize * GeoMeasure.MetresPerDegreeNorth(middle);
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{task.Id}: {grid.MaximumRow} rows × {grid.MaximumColumn} columns of cells about {metres:F1} m high "
            + $"over {partfield.Designator} ({partfield.Area} m²), {saved.Diagnostics.Count} save diagnostics"));

        var loaded = (await TaskDataSet.LoadAsync(store)).TaskDataSet;
        var read = await loaded.ReadGridCellsAsync(loaded.TaskData.Tasks[0].Grids[0]);
        foreach (var row in new[] { 0, read.Rows - 1 })
        {
            var value = read.GetValues(row, 0).Single();
            var presentation = value.Variable.ValuePresentation!.Target!;
            var shown = Math.Round(presentation.GetDisplayValue(value.Value)!.Value, presentation.NumberOfDecimals);
            var unit = presentation.UnitDesignator;
            output.WriteLine(
                string.Create(CultureInfo.InvariantCulture, $"  row {row}: {value.Value} raw = {shown} {unit}"));
        }
    }
}
