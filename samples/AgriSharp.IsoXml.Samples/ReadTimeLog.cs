using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Records a TimeLog as a task controller would, then reads it back and shows each value as the device presents it,
/// found with <c>IsoTaskData.FindLoggedSource</c>.
/// </summary>
public static class ReadTimeLog
{
    // A sprayer whose device element DET1 reports the total area (DDI 0x0074) in m², presented as ha (scale 0.0001).
    private const string TaskData =
        """
        <ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="Sample TC" ManagementSoftwareVersion="1.0" DataTransferOrigin="2">
          <TSK A="TSK1" B="Spraying" G="4"/>
          <DVC A="DVC1" B="Sprayer" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
            <DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"><DOR A="10"/></DET>
            <DPD A="10" B="0074" C="1" D="16" F="30"/>
            <DVP A="30" B="0" C="0.0001" D="2" E="ha"/>
          </DVC>
        </ISO11783_TaskData>
        """;

    public static async Task RunAsync(TextWriter output)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        var set = (await TaskDataSet.LoadAsync(store)).TaskDataSet;
        var task = set.TaskData.Tasks[0];

        // Writing: the header says which values the records hold; here the position with its status and the total area
        // of DET1.
        var header = new TimeLogHeader(
            [new TimeLogValueDefinition(new IsoDdi(0x0074), new IsoId("DET", 1))],
            new TimeLogPositionLayout
            {
                Latitude = TimeLogField.Logged,
                Longitude = TimeLogField.Logged,
                PositionStatus = TimeLogField.Logged,
            });
        await using (var log = set.CreateTimeLog(task, header))
        {
            // Times are those of the task controller's clock, without a time zone.
            var start = new DateTime(2026, 5, 4, 8, 0, 0, DateTimeKind.Unspecified);
            for (var i = 0; i < 3; i++)
            {
                var entry = new TimeLogEntry
                {
                    Time = start.AddSeconds(i),
                    Position = new GeoPosition(47.5 + (i * 0.0001), 8.5),
                    PositionStatus = IsoPositionStatus.RtkFixedInteger,
                };
                entry.Values.Add(header.ValueDefinitions[0], 1200 * i);
                await log.WriteAsync(entry);
            }

            // The TLG element and its TLG00001.XML and .BIN files are added to the set only now.
            await log.CommitAsync();
        }

        var saved = new MemoryTaskDataStore();
        await set.SaveAsync(saved);

        // Reading: load the set and open the task's TimeLog. Records are read one at a time from the file.
        var loaded = (await TaskDataSet.LoadAsync(saved)).TaskDataSet;
        await using var reader = await loaded.OpenTimeLogAsync(loaded.TaskData.Tasks[0].TimeLogs[0]);

        // Each definition names a DDI and a device element; the element's process data says how to show the value.
        // Looked up once per definition, not per record.
        var sources = reader.Header.ValueDefinitions.ToDictionary(d => d, loaded.TaskData.FindLoggedSource);
        await foreach (var record in reader)
        {
            foreach (var value in record.Values)
            {
                var source = sources[value.Definition];
                var element = source?.Element;
                var presentation = source?.ValuePresentation;
                var shown = presentation?.GetDisplayValue(value.Value) is { } display
                    ? display.ToString("F" + presentation.NumberOfDecimals, CultureInfo.InvariantCulture) + " " + presentation.UnitDesignator
                    : value.Value.ToString(CultureInfo.InvariantCulture);
                output.WriteLine(
                    string.Create(CultureInfo.InvariantCulture, $"{record.Time:HH:mm:ss} {record.Position?.Latitude:F4} {element?.Element.Designator}: {shown}"));
            }
        }

        // Problems in the file (a truncated record, values out of order) are diagnostics of the reader.
        output.WriteLine($"{reader.Diagnostics.Count} diagnostics");
    }
}
