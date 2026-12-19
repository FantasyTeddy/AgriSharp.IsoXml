# Getting started

AgriSharp.IsoXml reads, writes, converts and validates ISOXML task data (ISO 11783-10). It targets .NET 10 and
.NET Standard 2.0 (.NET Framework 4.7.2 and later).

## Install

```shell
dotnet add package AgriSharp.IsoXml
```

## Load a set

A task data set is a `TASKDATA.XML` and the files next to it, such as TimeLogs and grids. `TaskDataSet.LoadAsync`
accepts a path to a folder, a zip file or a single XML file, a `Stream`, or any `ITaskDataSource`
(see [Storage](storage.md)).

```csharp
using AgriSharp.IsoXml;

var loaded = await TaskDataSet.LoadAsync("TASKDATA.zip");
foreach (var diagnostic in loaded.Diagnostics)
{
    Console.WriteLine(diagnostic);   // e.g. "TASKDATA.XML(12,5) ISO11783_TaskData/TSK[3] [TSK4]: error ISOX1001: ..."
}

var set = loaded.TaskDataSet;
```

In a folder or zip file, the `TASKDATA.XML` closest to the root is used. A path to a file is loaded as a zip file if
its content is a zip archive; otherwise it must end in `.xml`.

## Results and diagnostics

Problems in the data do not throw. Every operation returns a result with a list of `Diagnostic` objects, each with a
stable code, a severity and a message. `HasErrors` tells whether any of them is an error, and `ThrowIfErrors()` throws
an `IsoXmlDiagnosticsException` if so:

```csharp
var set = (await TaskDataSet.LoadAsync(path)).ThrowIfErrors().TaskDataSet;
```

`LoadOptions.Strict` does the same while loading. Exceptions are thrown when a file cannot be read at all
(`IsoXmlFormatException`), when a size limit is exceeded (`IsoXmlLimitExceededException`), and for I/O errors and
invalid arguments. See [Working with diagnostics](working-with-diagnostics.md) and the
[diagnostics catalog](diagnostics.md).

## Change the model and save

`set.TaskData` is the content of `TASKDATA.XML`: an `IsoTaskData` with lists such as `Customers`, `Farms`,
`Partfields`, `Tasks` and `Devices`. Each ISOXML element has a class (`IsoCustomer`, `IsoTask`, ...) in the
`AgriSharp.IsoXml.Model` namespace. Optional attributes are nullable properties; `null` means the attribute is absent.

```csharp
var customer = set.TaskData.Customers.Single();
customer.FirstName = "Anna";

// Back to where the set was loaded from: the folder, XML file or zip file is updated in place.
var saved = await set.SaveAsync();

// Or somewhere else: a path ending in .zip writes a zip file, .xml a single XML file, any other path a folder.
saved = await set.SaveAsync("export.zip", new SaveOptions { Overwrite = true });
```

A loaded set reads its TimeLogs and other files from its source when they are needed, so the source must stay
available while the set is used. Load with `LoadOptions.Detach` to copy them into memory instead. A set is not
thread-safe.

Saving keeps content the library does not know, such as proprietary attributes and elements, and writes a loaded set
as it was read, except for whitespace and attribute order. `SaveOptions.Normalize` writes canonical element order and
formatting, and `SaveOptions.DropUnknownContent` leaves unknown content out.

## IDs and references

An `IsoId` is an element ID such as `TSK1`: a three-letter type code and a signed number. The library takes negative
numbers (`TSK-1`) to mark IDs created by a task controller and positive ones IDs created by farm management software;
it has not verified this split against the standard.

```csharp
var id = new IsoId("TSK", 1);
var parsed = IsoId.Parse("TSK-12");
```

IDs are not assigned automatically. `set.NextId<T>()` returns one for an element of type `T` that nothing in the task
data, its external files or the link list has or names: one past the furthest number of that type code there. Its sign
follows the set's `DataTransferOrigin`: negative for a task controller, otherwise positive. Nothing is reserved, so add
the element before asking for the next ID:

```csharp
var task = new IsoTask { Id = set.NextId<IsoTask>(), Designator = "Fertilizing", Status = IsoTaskStatus.Planned };
set.TaskData.Tasks.Add(task);
```

Taking the number after the furthest one, rather than filling a gap, means that the ID of a removed element is not
given out again while the set names a higher one or still refers to it; this choice is the library's. IDs the set
cannot see are not counted: those in an external file that could not be read, in TimeLog files, or in unknown
content. Each call reads the whole set.

A reference between elements is a `Ref<T>`. Loading resolves references, so `Target` holds the referenced object. A
reference whose ID names no element stays unresolved: `IsResolved` is false, `Id` holds the ID, and loading reports
it (ISOX2001). An element converts implicitly to a reference; `Ref.To(element)` and `Ref.Unresolved<T>(id)` are the
named alternatives.

```csharp
task.Customer = customer;                       // implicit conversion to Ref<IsoCustomer>
var name = task.Customer?.Target?.LastName;
```

`set.TaskData.Find(id)` returns the element with an ID, at any depth and including elements from external files, or
`null`. `Find<T>(id)` returns it only if it is a `T`. A diagnostic names its element directly in `Element` (see
[Working with diagnostics](working-with-diagnostics.md#diagnostic)).

```csharp
var customer = set.TaskData.Find<IsoCustomer>(IsoId.Parse("CTR1"));
```

Each call of `Find` searches the whole set. To look up many top-level elements by ID, such as every partfield on a map,
build a dictionary once from their list:

```csharp
var partfields = new Dictionary<IsoId, IsoPartfield>();
foreach (var partfield in set.TaskData.Partfields)
{
    if (partfield.Id is { } id && !partfields.ContainsKey(id))
    {
        partfields.Add(id, partfield);   // keep the first of several with one ID, as Find does
    }
}
```

Build it again after changing the set.

Elements with a designator, the name a user sees, implement `IIsoDesignated`, so an app can show a name for any element
without a case for each type. A required designator that the file lacks, or that has not been set yet, is empty.
Customers and workers have a last and a first name instead:

```csharp
string? NameOf(IsoElement element) => element switch
{
    IIsoDesignated { Designator: { } designator } => designator,
    IsoCustomer customer => customer.LastName,
    IsoWorker worker => worker.LastName,
    _ => null,
};
```

## Dates and times

Dates and times of the task data, such as the start of a task's time period (`IsoTime.Start`), are `IsoDateTime`
values: the value as written (`Value`) and its offset from UTC (`Offset`), which is `null` when the file states none.
Files often hold local times without an offset. XML Schema reads such a time as the local time of some unspecified
place; implementations such as isoxml-go read it as the local time of the system that wrote the file. Two values are
equal only if both the value and the offset are: `08:00+01:00` and `07:00Z` are not.

To order times, compare `Value` when none of them has an offset; that is exact as long as they come from one clock
(not, e.g., across a change from summer to winter time, or from task controllers in different zones). Otherwise turn
each into a point in time with `ToDateTimeOffset`, which uses the offset you give for values without one, e.g. that
of the task controller's time zone. Leave out times that are missing or could not be read: they hold the default
value, the start of the year 1 without an offset. Such a time would come first, or, with a positive assumed offset,
`ToDateTimeOffset` throws for it. Loading reports them (ISOX1005, ISOX1001; see [Missing and unreadable values](working-with-diagnostics.md#missing-and-unreadable-values)).

```csharp
var assumed = TimeSpan.FromHours(1);
var first = task.Times.Where(t => t.Start != default).MinBy(t => t.Start.ToDateTimeOffset(assumed));
```

A time with an offset and one without cannot always be ordered: XML Schema leaves such a pair undecided when the
time without an offset, read as if it were UTC, is 14 hours or less from the other in UTC, 14 hours being the largest
offset it allows. The assumed offset decides it for you, so choose it rather than treating times without an offset as
UTC. TimeLog records have times on the same clock as plain `DateTime` values (see [TimeLogs](timelogs.md)); convert
them with the same offset before comparing them with task times.

## Build a model in code

```csharp
var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
set.TaskData.ManagementSoftwareManufacturer = "Sample FMIS";
set.TaskData.ManagementSoftwareVersion = "1.0";

var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" };
var task = new IsoTask { Id = new IsoId("TSK", 1), Designator = "Spring fertilizing", Status = IsoTaskStatus.Planned, Customer = customer };
set.TaskData.Customers.Add(customer);
set.TaskData.Tasks.Add(task);

await set.SaveAsync("TASKDATA");   // a folder
```

Give each element whose ID is required one before saving; only the IDs of points, polygons and line strings are
optional. A save reports an element without its ID as a missing required attribute (ISOX1005), and each reference to
it (ISOX2004). Required attributes of elements created in code count as
missing until they are set. The list an element is added to sets its `Parent`; `set.Contains(element)` tells whether
an element is part of the set, and `element.IsDescendantOf(device)` whether it lies inside another one.

## Samples

- [LoadAndSave.cs](../samples/AgriSharp.IsoXml.Samples/LoadAndSave.cs): save a zip file, load it, change it, save
  it as a folder.
- [BuildModelInCode.cs](../samples/AgriSharp.IsoXml.Samples/BuildModelInCode.cs): a customer, a farm and a task that
  references both.

## Next

- [Storage](storage.md)
- [Working with diagnostics](working-with-diagnostics.md)
- [Versions and conversion](versions-and-conversion.md)
- [TimeLogs](timelogs.md)
- [Grids](grids.md)
- [DDI data dictionary](ddi-dictionary.md)
