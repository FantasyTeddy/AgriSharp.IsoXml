# AgriSharp.IsoXml

A .NET library for reading, writing, converting and validating ISOXML task data (ISO 11783-10), the format farm
management systems and ISOBUS task controllers exchange tasks, field boundaries, prescription maps and logged data in.

> **Status:** 0.x. The library is tested against real task data sets from several sources, but the API may still
> change between minor versions.

## Install

```shell
dotnet add package AgriSharp.IsoXml
```

Targets .NET 10 and .NET Standard 2.0; tested on .NET 10 and .NET Framework 4.7.2.

## Example

```csharp
using AgriSharp.IsoXml;

// A folder that contains TASKDATA.XML, a zip file or a single XML file.
var loaded = await TaskDataSet.LoadAsync("TASKDATA.zip");
foreach (var diagnostic in loaded.Diagnostics)
{
    Console.WriteLine(diagnostic); // problems in the data are reported, not thrown
}

var set = loaded.TaskDataSet;
foreach (var task in set.TaskData.Tasks)
{
    Console.WriteLine($"{task.Id} {task.Designator}: {task.Status}");
}

set.TaskData.Customers[0].LastName = "Miller";
await set.SaveAsync("TASKDATA", new SaveOptions { Overwrite = true });
```

## Features

- A typed object model (`IsoTask`, `IsoPartfield`, `IsoDevice`, …) with references, enumerations and nullability.
- Faithful round trips: content the standard does not define, the order of elements and values as they were written
  are kept when a set is saved again (whitespace and attribute order are not).
- Diagnostics with stable codes instead of exceptions for problems in the data; messages can be translated from their
  arguments.
- ISOXML versions 3 and 4, and conversion between them that reports every change.
- Validation: schema structure per version, references, and rules such as grid file sizes and partfield areas.
- TimeLogs: reading and writing the binary log files, with the device element tree to relate values to devices.
- Grids: reading and writing prescription maps of type 1 and 2.
- Async I/O over folders, zip files, memory or a storage of your own.
- The DDI data dictionary, read from the isobus.net export you download yourself; no DDI data ships with the library.

## Documentation

- [Getting started](https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/main/docs/getting-started.md)
- [All guides](https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/main/docs/README.md): storage, diagnostics,
  versions and conversion, TimeLogs, grids, the DDI dictionary
- [Diagnostic codes](https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/main/docs/diagnostics.md)
- [Samples](https://github.com/FantasyTeddy/AgriSharp.IsoXml/tree/main/samples/AgriSharp.IsoXml.Samples), each run
  by the tests

ISO 11783-10 itself is not included; it is available from ISO.

## Building

Requires the .NET 10 SDK. The tests run on .NET 10 and, on Windows, on .NET Framework. Some tests download public
ISOXML sample data from other repositories at pinned commits into `.testfiles/`.

```shell
dotnet build
dotnet test
```

## Licence

Apache License 2.0, see [LICENSE](https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/main/LICENSE).
