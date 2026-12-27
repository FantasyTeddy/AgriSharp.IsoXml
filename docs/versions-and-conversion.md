# Versions and conversion

The library supports ISOXML versions 3 and 4 (`IsoVersion.V3` and `IsoVersion.V4`). The numeric value of
`IsoVersion` equals the `VersionMajor` attribute of `ISO11783_TaskData`. The differences between the versions that
the library knows are those of the schemas TaskFile V3-3 and V4-3.

## The version of a set

`set.TaskData.VersionMajor` and `set.TaskData.VersionMinor` hold the version. A set created in code gets the version
passed to the constructor, with minor version 3:

```csharp
var set = new TaskDataSet(IsoVersion.V3, IsoDataTransferOrigin.Fmis);
```

## What loading does with versions

Loading reads sets of both versions into the same model. The version in `TASKDATA.XML` decides which schema rules
the structural checks apply, e.g. child counts: version 3 requires at least two points in a line string, while version 4
accepts one.

Loading does not reject or report content because the set's version does not define it; the content is kept.
Saving and `ValidateAsync` report it, as not defined in the version (ISOX1006) or no longer defined in it (ISOX1009).
A save writes such content anyway, so a version 3 set with version 4 elements is saved with them. To change the
content to fit another version, convert the set.

A set whose `VersionMajor` is neither 3 nor 4 can still be loaded; the value is reported as not defined by the
standard (ISOX1002), and the rules of version 4 apply to its checks. It cannot be converted (ISOX7007).

Versions 1 and 2 are not supported: such a set is read as far as it matches the later versions, so parts of it may be
missing or misread. One difference is known and handled: a [TimeLog header that does not describe its
records](timelogs.md#timelogs-of-versions-1-and-2).

## ConvertAsync

`ConvertAsync` converts the set to another version, in place:

```csharp
var result = await set.ConvertAsync(IsoVersion.V3);
foreach (var diagnostic in result.Diagnostics)
{
    Console.WriteLine(diagnostic.Message);
}

if (!result.HasErrors)
{
    await set.SaveAsync("TASKDATA-v3.zip");
}
```

What means the same in both versions is changed; what would need an interpretation is refused. After a conversion,
the version is the target version with minor version 3. Converting to the set's own version changes nothing.
Content the library does not know, TimeLogs and grids are not changed. Only versions 3 and 4 are targets; any other
value throws `ArgumentOutOfRangeException`.

### What is reported

Converting to version 3:

- removes the elements and attributes that only version 4 defines, such as attached files with the files they name,
  base stations, control assignments, guidance with its point files, product relations, task controller capabilities,
  the link list, and the IDs of polygons, line strings and points (ISOX7001, a warning);
- clears the control source flag of device process data (ISOX7002, a warning);
- writes the points of binary point files into the task data (ISOX7005, information).

Converting to version 4 rounds coordinates read with more than 9 fraction digits (ISOX7006, information).

In the task data and external XML files of a version-4 set, coordinates with more than 9 fraction digits are not
reported: many exporters write them so. Loading, validation and saving keep them as read; a save with
`SaveOptions.Normalize` rounds them to 9. A save copies TimeLog headers as they are; a header read from a file and
written for a new TimeLog has its fixed latitude and longitude rounded to 9.

A change made to many elements is reported once, at the first of them, with their number. What is refused is
reported for each element.

### Refusals

The conversion is refused, and nothing changes, if:

- a value is not defined in the target version, such as the task status `IsoTaskStatus.Template` for version 3
  (ISOX7003). The library does not replace it with another value;
- something cannot be converted without an interpretation (ISOX7004), such as an allocation stamp with two
  positions, or an external file that cannot be read. The argument `ConversionRefusal` says why;
- the set's own version is neither 3 nor 4 (ISOX7007).

Then `HasErrors` is true, and the other diagnostics describe what the conversion would change once the errors are
resolved. Set a value the target version defines, or remove the element, and convert again.

### Strict

With `ConversionOptions.Strict`, a conversion that would lose content throws an `IsoXmlDiagnosticsException` with all
diagnostics, and the set is unchanged. This covers warnings (anything removed or changed) as well as errors.
Information, such as inlined point files or rounded coordinates, is allowed, and such a conversion is applied:

```csharp
try
{
    await set.ConvertAsync(IsoVersion.V3, new ConversionOptions { Strict = true });
}
catch (IsoXmlDiagnosticsException ex)
{
    // ex.Diagnostics lists what the conversion would remove, change or refuse.
}
```

### Preview

`PreviewConversionAsync` reports what `ConvertAsync` would change, without changing anything: the same diagnostics,
including information and refusals. A user can then decide whether to convert:

```csharp
var preview = await set.PreviewConversionAsync(IsoVersion.V3);
if (!preview.HasErrors && Confirm(preview.Diagnostics))
{
    await set.ConvertAsync(IsoVersion.V3);
}
```

`ConversionOptions` do not apply: a preview reports what Strict would refuse instead of throwing. Previewing a
conversion to version 3 reads the point files into memory, as converting does. Do not change the set between the
preview and the conversion, or the conversion may report differently.

## Converting a copy

To keep the original set as it is and have the converted one too, convert a copy. One way is to save the set into a
`MemoryTaskDataStore` and load it again:

```csharp
var store = new MemoryTaskDataStore();
await set.SaveAsync(store);
var copy = (await TaskDataSet.LoadAsync(store)).TaskDataSet;

var result = await copy.ConvertAsync(IsoVersion.V3);
```

Do not change the set while the conversion runs: it reads the point files before it changes anything.

See [ConvertVersion.cs](../samples/AgriSharp.IsoXml.Samples/ConvertVersion.cs) for a runnable example.
