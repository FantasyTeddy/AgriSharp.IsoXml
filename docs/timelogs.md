# TimeLogs

A TimeLog (`TLG`) holds the values a task controller logged while a task ran. It consists of two files of the set: a
header `TLGnnnnn.XML`, which says what each record holds, and a binary file `TLGnnnnn.BIN` with the records. The
types are in the `AgriSharp.IsoXml.TimeLogs` namespace; the snippets also use `AgriSharp.IsoXml.Model` and
`AgriSharp.IsoXml.Geometry` (for `GeoPosition`), and `System.Diagnostics` (for `Stopwatch`).

## Reading

`OpenTimeLogAsync` reads the header and returns a `TimeLogReader` for one pass over the records. Records are read one
at a time, so memory use does not grow with the file.

```csharp
var timeLog = set.TaskData.Tasks[0].TimeLogs[0];
await using var reader = await set.OpenTimeLogAsync(timeLog);
await foreach (var record in reader)
{
    Console.WriteLine($"{record.Time:HH:mm:ss} {record.Position?.Latitude} {record.Position?.Longitude}");
    foreach (var value in record.Values)
    {
        Console.WriteLine($"  DDI {value.Definition.Ddi} of {value.Definition.DeviceElementId}: {value.Value}");
    }
}
```

`reader.Header.ValueDefinitions` lists the values the records can hold (the header's `DLV` elements). A record holds
`Time`, `Position` (with altitude if logged), `PositionStatus`, `Pdop`, `Hdop`, `Satellites`, `GpsUtcTime`, and the
`Values` logged in it. Values are raw, before scaling. `record.TryGetValue(definition, out var raw)` finds one value.

The reader does not check positions. North and east are stored in units of 0.0000001°, so a damaged or wrong record can
hold up to ±214.7483647°; check `Latitude` (±90) and `Longitude` (±180) before drawing a position. `PositionStatus` holds
the logged byte even where `IsoPositionStatus` names no value for it (9 to 13 and 16 to 255). To tell whether it is a named one:
`record.PositionStatus is { } status && Enum.IsDefined(typeof(IsoPositionStatus), status)`.

A record holds only the values that changed or were due. `ReadStatesAsync` carries the others forward: each state
holds the record, the last known position, and the last known value of each definition.

```csharp
await foreach (var state in reader.ReadStatesAsync())
{
    if (state.TryGetValue(reader.Header.ValueDefinitions[0], out var raw)) { /* ... */ }
}
```

Enumerate a reader once, either directly or through `ReadStatesAsync`. To read the records again, open the TimeLog
again.

A reader is both `IAsyncEnumerable<TimeLogRecord>` and `IAsyncDisposable`, so `reader.ConfigureAwait(false)` is
ambiguous and does not compile. Cast it first:
`await foreach (var record in ((IAsyncEnumerable<TimeLogRecord>)reader).ConfigureAwait(false))`.

`reader.Length` is the size of the binary file in bytes, or `null` if its storage does not state it. With each
record's `ByteOffset`, it tells how far reading has come:

```csharp
await foreach (var record in reader)
{
    if (reader.Length is { } length && length > 0)
    {
        progress.Report((double)record.ByteOffset / length);
    }
}
```

Reading awaits only when the reader needs more data from storage. If the binary file is already in memory, a loop over
the records never yields, so on a single-threaded host such as Blazor WebAssembly the page does not update until the
loop ends. Yield every 50 milliseconds or so; a record holds 0 to 255 values, so a count of records is a poor measure
of time. In Blazor WebAssembly, `await Task.Delay(1)` lets the page render; `Task.Yield()` does so less reliably:

```csharp
var sinceYield = Stopwatch.StartNew();
await foreach (var record in reader)
{
    if (sinceYield.ElapsedMilliseconds >= 50)
    {
        await Task.Delay(1);
        sinceYield.Restart();
    }
}
```

An open reader does not block the set: between records, on the same thread, you may read other TimeLogs or files,
validate, convert, add TimeLogs, change the task data, and save. A reader of a set loaded from a folder or a file keeps the
binary file it opened when its enumeration started, so changes made after that do not affect the records it returns. Changes made between
`OpenTimeLogAsync` and the start of the enumeration do: a removed binary file makes the enumeration throw, and a
replaced one is read with the header read when the TimeLog was opened. On Windows, saving back to the zip file a set was
loaded from fails with an `IOException` while a reader of that set is open; dispose the reader first, or load with
`LoadOptions.Detach`. A set loaded from a stream reads from that stream: keep it open and unchanged until the last reader is done. None of this
makes a set safe to use from several threads at the same time.

### Damaged data and diagnostics

Damaged data does not throw. The record after it carries an `Issue` (`TimeLogIssue` flags: `SkippedBytes`,
`SameTime`, `EarlierTime`, `Truncated`, `InvalidValueIndex`), and `SkippedBytes` counts the bytes skipped before it.
Bytes at the end that hold no readable record are counted in `reader.UnreadBytes`. The standard does not say how to
read damaged data; the reader follows other implementations.

`reader.Diagnostics` lists the problems found in the header when the TimeLog is opened. When the enumeration ends
or the reader is disposed, it is replaced by a list that also sums up the problems in the records, one diagnostic
per kind (ISOX5021 to ISOX5026). `reader.ThrowIfErrors()` throws if there are errors.

`OpenTimeLogAsync` throws `IsoXmlFormatException` if the TimeLog has no file name, if its type is not 1 (binary), if
the set lacks the header or the binary file, if the header does not describe the records, or if a binary file needed to
tell what the records hold ([versions 1 and 2](#timelogs-of-versions-1-and-2)) is damaged. It throws
`IsoXmlLimitExceededException` if the header is larger than `LoadOptions.MaxSetSize`, and `ArgumentException` only for
a TimeLog that is not part of the set.

`ValidateAsync` reads the header of every binary TimeLog, even without its binary file, and reports what opening it
would find (ISOX5019, ISOX5020), or that opening it would fail for the header (ISOX5032). It does not read the records.

### TimeLogs of versions 1 and 2

The library supports versions 3 and 4 only. In sets of earlier versions, a header can give values for the time and the
position, which would make them the same for every record, although every record holds its own time and all nine position
fields. `OpenTimeLogAsync` then reads the fields from the records, warns (ISOX5034), and `reader.Header.Position` shows
every field as logged. It does so only if the set states version 1 or 2, the header gives the time, latitude, longitude
and status and leaves no position field to the records, and the first record fits that layout but not the header's. This rests on ADAPT's ISOv4Plugin, which reads
such TimeLogs so too, and on an export of an old AGCO terminal, not on the standard.

`ReadTimeLogHeadersAsync` and `ValidateAsync` do not read the binary file, so they take the header as it is written.
Changing `VersionMajor` to 3 or 4 does not correct the headers: the TimeLogs are then no longer read this way.

## Writing into a set

`CreateTimeLog` starts a new TimeLog for a task of the set. Records are kept in memory until `CommitAsync`, which adds
a `TLG` element to the task and the two files to `set.Files`. Disposing without a commit discards it. A TimeLog in
memory holds at most 2 GB of records: `WriteAsync` refuses a record that could pass that with an
`IsoXmlLimitExceededException`, writing nothing, so what was written can still be committed.

```csharp
var definition = new TimeLogValueDefinition(new IsoDdi(0x0074), new IsoId("DET", 1));
var header = new TimeLogHeader(
    [definition],
    new TimeLogPositionLayout
    {
        Latitude = TimeLogField.Logged,
        Longitude = TimeLogField.Logged,
        PositionStatus = TimeLogField.Logged,
    });

await using (var log = set.CreateTimeLog(task, header))
{
    var entry = new TimeLogEntry
    {
        Time = new DateTime(2026, 5, 4, 8, 0, 0, DateTimeKind.Unspecified),
        Position = new GeoPosition(47.5, 8.5),
        PositionStatus = IsoPositionStatus.RtkFixedInteger,
    };
    entry.Values.Add(definition, 1200);
    await log.WriteAsync(entry);

    IsoTimeLog added = await log.CommitAsync();   // e.g. TLG00001
}
```

The writer copies what it needs, so one `TimeLogEntry` can be reused: change it, call `entry.Values.Clear()`, add
the next record's values and write it again.

### The header

`TimeLogValueDefinition(ddi, deviceElementId)` names the DDI and the device element (`DET`) that logs the value.
A header numbers its definitions in the order given and holds at most `TimeLogHeader.MaxValueDefinitions` (255).

`TimeLogPositionLayout` says for each position field whether it is absent (the default), logged in every record
(`TimeLogField.Logged`), or fixed by the header (`TimeLogField.Fixed(value)`). If any field is present, the latitude,
longitude and status are required; the header checks this when it is created.

### Times

`TimeLogEntry.Time` and `TimeLogRecord.Time` are times of the task controller's clock, with
`DateTimeKind.Unspecified`: the file does not state the clock's time zone. Writing a time of another kind throws
`ArgumentException`. Once the offset is known, use `new DateTimeOffset(record.Time, offset)`. `GpsUtcTime` is UTC,
with `DateTimeKind.Utc`.

The file holds whole units. Times are truncated to whole milliseconds; latitude and longitude are rounded to 1e-7
degrees, and the dilutions of precision to tenths.

The standard sets no rule for the order of the times, but readers that follow isoxml-go, this library's included, skip a
record whose time is on an earlier day than the previous record's, more than an hour earlier on the same day, or more
than three days later, as damaged data. Writing such a record throws `ArgumentException` and writes nothing. Start a
new TimeLog after a pause of more than three days, or when the clock was set back by more than an hour or to an earlier
day.

## Writing to a stream

For logs that should reach a file as they are written, e.g. on a task controller, use `TimeLogWriter` on a stream.
It buffers records; `FlushAsync` writes them out, and disposing flushes and closes the stream unless `leaveOpen` is
set. Write the header with `TimeLogHeader.WriteXmlAsync`, and reference both files from a `TLG` element of the task.

```csharp
await using (var writer = new TimeLogWriter(File.Create("TLG00001.BIN"), header))
{
    await writer.WriteAsync(entry);
    // writer.BytesWritten is the length of the binary file, for IsoTimeLog.FileLength.
}

using (var xml = File.Create("TLG00001.XML"))
{
    await header.WriteXmlAsync(xml);
}
```

## Reading only the headers

To learn what TimeLogs record without reading their records, such as which device elements each logs, read their
headers. `set.ReadTimeLogHeadersAsync(timeLogs)` reads them in one pass over the set's source, without the binary
files, and gives one result per TimeLog:

```csharp
await foreach (var read in set.ReadTimeLogHeadersAsync(task.TimeLogs))
{
    if (read.Header is { } header)
    {
        var elements = header.ValueDefinitions.Select(d => d.DeviceElementId).OfType<IsoId>().Distinct();
    }
    else
    {
        // read.Diagnostics says why: the header is missing (ISOX5013), unusable (ISOX5004) or unreadable (ISOX5032)
    }
}
```

For many TimeLogs in a zip file this costs far less than opening each with `OpenTimeLogAsync`: unless the set was
loaded with `LoadOptions.Detach`, each open reads the zip's directory again, which takes longer the more entries the zip
has. A TimeLog whose binary file is missing still gives its header, and a header that cannot be read does not stop the
others. As with records, reading what the set holds in memory never yields, so on a single-threaded host pause every
50 milliseconds or so while enumerating (see [Reading](#reading)). While the enumeration runs, a set loaded from a zip
file by its path keeps that file open for reading, so saving over it fails until the enumeration ends. To relate the
logged device element IDs to the devices, see the next section.

## Relating values to devices

A value definition names a DDI and a device element ID. `set.TaskData.FindLoggedSource(definition)` returns where the
value comes from, a `LoggedValueSource` (namespace `AgriSharp.IsoXml.Devices`):

- `Element`: the device element (DET) the value names, in the tree of the device that has it (`Tree`).
- `ProcessData`: the element's process data (DPD) with the DDI.
- `Property`: if there is no such process data, a property (DPT) with the DDI instead.
- `ValuePresentation`: the value presentation (DVP) of the one found.

The standard does not say which process data or property gives the presentation. Implementations (ISOv4Plugin and
isoxml-go) take the process data; isoxml-go, following IO-Tool, falls back to a property. `FindLoggedSource` returns
`null` if the header gives no valid DDI or element ID, or logs the value from a PGN, or no device has the element:

```csharp
var source = set.TaskData.FindLoggedSource(value.Definition);
var presentation = source?.ValuePresentation;
double? shown = presentation?.GetDisplayValue(value.Value);   // (raw + Offset) × Scale
```

A value definition can also name a PGN, with the bits of the value in it (`Pgn`, `PgnStartBit`, `PgnStopBit`; DLV
attributes D, E and F). The header reads DDI and PGN independently, so a DDI does not tell whether a value comes
from a PGN: test `definition.Pgn is not null`. `FindLoggedSource` returns `null` for it.

It builds the device's tree on each call, so look up each definition of `reader.Header.ValueDefinitions` once rather
than for every record. `source.Element` is the element in that tree, with its parent and children
(`IsoDevice.GetElementTree()`, see [DeviceTree.cs](../samples/AgriSharp.IsoXml.Samples/DeviceTree.cs)). Each call
builds its own tree, so to tell whether two values come from the same element, compare `source.Element.Element`.

`GetDisplayValue` returns the value as the device presents it, in `presentation.UnitDesignator`. It does not round;
show it with `presentation.NumberOfDecimals` decimals, the same as for a grid (see
[Showing a value](grids.md#showing-a-value)). It returns `null` if the offset or scale is missing or invalid. For the
value in the data dictionary's unit, see [DDI data dictionary](ddi-dictionary.md).

The tree is a snapshot; build it again after changing the device. Broken links within the device are listed in
`tree.Diagnostics`; loading, validation and saving report them too.

## Samples

- [ReadTimeLog.cs](../samples/AgriSharp.IsoXml.Samples/ReadTimeLog.cs): write a TimeLog into a set, read it back and
  show each value as the device presents it.
- [DeviceTree.cs](../samples/AgriSharp.IsoXml.Samples/DeviceTree.cs): a device as a tree of elements with their
  process data.
