# Working with diagnostics

The library reports problems in task data as diagnostics instead of throwing. An operation returns the data it could
read or write, together with a list of what it found. The [diagnostics catalog](diagnostics.md) lists every code with
its message and arguments.

The types are in the `AgriSharp.IsoXml.Diagnostics` namespace.

## Diagnostic

| Member | Meaning |
|---|---|
| `Code` | The stable ID, e.g. `ISOX2001` |
| `Severity` | `DiagnosticSeverity.Info`, `Warning` or `Error` |
| `Message` | The English message |
| `Location` | A `DiagnosticLocation`: `FilePath`, `Line`, `Column`, `ElementPath` (e.g. `ISO11783_TaskData/TSK[3]`) and `ElementId`; each is optional |
| `Element` | The element the diagnostic is about, or `null` for a problem with a file as a whole |
| `Arguments` | The values the message was formatted from |
| `Descriptor` | The `DiagnosticDescriptor`: `Id`, `Title`, `MessageFormat`, `DefaultSeverity`, `Category` and `HelpLink` |

`ToString()` formats a diagnostic like a compiler message:
`TASKDATA.XML(12,5) ISO11783_TaskData/TSK[3] [TSK4]: error ISOX1001: ...`.

To go from a diagnostic to its element, use `Element`:

```csharp
if (diagnostic.Element is { } element) { /* show it */ }
```

Every operation that reports a problem with an element sets it, also for elements without an ID, such as most points,
and for the second of two elements with the same ID (ISOX2002, ISOX2005). It stays the same object when the model
changes: for an element removed since, or one inside it, `set.Contains(element)` is false. A diagnostic about an
unknown child element (ISOX1004) names the element that holds it. Diagnostics about an element also carry its ID in
`Location.ElementId`, if it has one that can be read. A diagnostic keeps its element, and with it the whole model, in
memory.

Codes are stable, so an application can filter or re-rank diagnostics by code. The static class `IsoXmlDiagnostics`
holds the built-in descriptors, for comparisons without string literals:

```csharp
var unresolved = result.Diagnostics.Where(d => d.Descriptor == IsoXmlDiagnostics.UnresolvedReference);
var problems = result.Diagnostics.Where(d => d.Severity != DiagnosticSeverity.Info);
```

The codes are grouped by category: `ISOX1xxx` structure, `ISOX2xxx` references, `ISOX3xxx` semantics, `ISOX5xxx`
the files of a set, `ISOX6xxx` the DDI data dictionary, `ISOX7xxx` conversion.

An error means the data violates the standard or could not be processed; a warning, a likely problem that does not
make the data invalid; information, something worth knowing, such as preserved unknown content or a lossless change.
Damaged binary files are graded by kind. A grid or point file that does not match the task data that describes it
(too long, or ending within a point) is an error: such files are planned and written whole, so the file is corrupt
(a grid file that is too short cannot be read at all). A TimeLog that ends within a record, or holds bytes that are
skipped or not read, is only a warning: a task controller that loses power while logging can leave such a file, and
the records before the damage, and after skipped bytes, are still read.

`Descriptor.HelpLink` is the code's entry in [the catalog](diagnostics.md) at the version of the library the app
uses, so an app can link a diagnostic to its explanation. A prerelease version links to the catalog on the main branch.

### Element paths

`Location.ElementPath` says where the element is in the file named by `Location.FilePath`: the element codes from the
file's root down to the element, each with its position among the elements of the same code in its parent, counted
from 0. The root has no position:

| File | Path |
|---|---|
| `TASKDATA.XML` | `ISO11783_TaskData/TSK[3]/TZN[0]/PDV[1]`: the second `PDV` of the first `TZN` of the fourth `TSK` |
| An external file, e.g. `PFD00001.XML` | `XFC/PFD[2]/PLN[0]`: `XFC` is the root of an external file; `PFD[2]` is the third partfield in that file, not the third in `set.TaskData.Partfields` |
| `LINKLIST.XML` | `ISO11783LinkList/LGP[0]/LNK[2]` |

`FilePath` names a file, for an element its XML file, in the folder of `TASKDATA.XML` in the source, as loading names
it: e.g. `TASKDATA/TASKDATA.XML`, `TASKDATA/PFD00001.XML` and `TASKDATA/GRD00001.BIN` for a zip that holds the set in a
folder, or the name of a single XML file such as `Field1.xml`; `TASKDATA.XML` and the names next to it for a set built
in code. Saving names the files as they are named next to `TASKDATA.XML`, e.g. `PFD00001.XML`, also when it writes them
into a folder of the source.

Every operation of a set locates an element this way: loading, validating, saving, converting and reading point files,
regions, grids and TimeLogs. `IsoDevice.GetElementTree()` has no set to ask, so for a device from an external file its
paths start at `ISO11783_TaskData`. A path describes the set as it was when the diagnostic was made; positions can
change with the model. `IsoElement.ElementCode` gives the code of an element, e.g. `TSK` for a task, so an app can show
it or relate a path segment to an element without its own table.

### Missing and unreadable values

A value that is missing or cannot be read reads as `null` where the property is nullable (optional values, IDs and
references), otherwise as its default: `0`, `(T)0` for an enumeration, `""` for text (a missing `IsoPartfield.Area` is
`0`). Loading reports both: ISOX1005 for a missing value, ISOX1001 for one that cannot be read, with the text as
written. Both name the attribute as the class and property name, then the element code and attribute name in
parentheses, e.g. `IsoPartfield.Area (PFD.D)`, so an application can mark the property of `Element`:

```csharp
foreach (var d in result.Diagnostics.Where(d => d.Code is "ISOX1001" or "ISOX1005" && d.Element is not null))
{
    var attribute = (string)d.Arguments[d.Code == "ISOX1001" ? 1 : 0]!;   // "IsoPartfield.Area (PFD.D)"
    var property = attribute.Substring(0, attribute.IndexOf(" (", StringComparison.Ordinal)).Split('.')[1];   // "Area"
    var written = d.Code == "ISOX1001" ? (string)d.Arguments[0]! : null;   // the text in the file
    // mark property of d.Element as missing, or as unreadable with the text written
}
```

These describe the set as it was loaded: a value set in code since is not missing any more. Validation and saving
report both again while they last: a missing value (ISOX1005), and one that could not be read (ISOX1001), whose text a
save writes back as it was; a strict save refuses either.

## Results

`LoadResult`, `SaveResult`, `ValidationResult`, `ConversionResult` and `DdiLoadResult` derive from `IsoXmlResult`,
and so does `TimeLogReader`. They have:

- `Diagnostics`: all diagnostics, in the order they were reported.
- `HasErrors`: whether any diagnostic has severity `Error`.
- `ThrowIfErrors()`: throws an `IsoXmlDiagnosticsException` if there are errors; otherwise returns the result.

## Strict mode and exceptions

`LoadOptions.Strict`, `SaveOptions.Strict` and `ConversionOptions.Strict` throw `IsoXmlDiagnosticsException`
instead of returning a result with errors. Its `Diagnostics` holds all diagnostics of the operation, including
warnings and information.

- A strict load fails on any error, including a value outside the schema's restrictions.
- A strict save fails without writing anything. Losing data is an error, so a set with a file that would be left out
  cannot be saved strictly, except over its own source. Without `Strict`, a save that reports errors still writes the
  set, and reports what it leaves out ([Storage](storage.md#saving)).
- A strict conversion also refuses warnings, i.e. any change that removes or changes content.

Other exceptions derive from `IsoXmlException` too: `IsoXmlFormatException` when a file cannot be read at all, and
`IsoXmlLimitExceededException` when a size limit is exceeded. File system and stream failures, invalid arguments and
invalid calls throw the usual .NET exceptions.

## What each operation reports

| Operation | Where | Reports |
|---|---|---|
| `TaskDataSet.LoadAsync` | `LoadResult` | Structure, references and files, as read |
| `TaskDataSet.SaveAsync` and the other saves | `SaveResult` | Structure, references and files, as written; content the set's version does not define (ISOX1006, ISOX1009) |
| `TaskDataSet.ValidateAsync` | `ValidationResult` | What a save would report, the set's files and TimeLog headers, and rules about meaning (ISOX3xxx) |
| `TaskDataSet.ConvertAsync` | `ConversionResult` | What the conversion changes or refuses (ISOX7xxx) |
| `TaskDataSet.PreviewConversionAsync` | `ConversionResult` | What the conversion would change or refuse, without changing anything (ISOX7xxx) |
| `TaskDataSet.OpenTimeLogAsync` | `TimeLogReader.Diagnostics` | Problems in the TimeLog header; after reading, problems in the records |
| `TaskDataSet.ReadTimeLogHeadersAsync` | `TimeLogHeaderResult.Diagnostics` | Problems in each TimeLog header, or why it cannot be read (ISOX1005, ISOX5004, ISOX5013, ISOX5032) |
| `TaskDataSet.ReadGridCellsAsync` | `GridCells.Diagnostics` | Missing or duplicate treatment zones (ISOX2011, ISOX2012), a file too long (ISOX5027) |
| `TaskDataSet.ReadPointsAsync` | `PointList.Diagnostics` | Problems with points and binary point files |
| `IsoDevice.GetElementTree` | `DeviceElementTree.Diagnostics` | Broken object ID links within the device (ISOX2007 to ISOX2010); loading, validation and saving report them too |
| `DdiDictionary.LoadIsobusNetExportAsync` | `DdiLoadResult` | Problems in the export (ISOX6xxx) |

To show one device's broken links as the entries of a list the app already shows, match them against the device's
tree: the codes alone do not say which device an entry is about, and loading, validation and saving report the same
descriptor and element that the tree does. Take a list of the set as it is now, such as a validation result after the
last change; load diagnostics still describe the device as it was read.

```csharp
var tree = device.GetElementTree();
var brokenLinks = validation.Diagnostics
    .Where(d => tree.Diagnostics.Any(t => t.Descriptor == d.Descriptor && t.Element == d.Element))
    .ToList();
```

## Validating

`ValidateAsync` checks the set without saving or changing it:

```csharp
var result = await set.ValidateAsync();
if (result.HasErrors) { /* ... */ }
```

It checks the structure against the schema of the set's version, the references as a save writes them, and the set's
files as loading reports them. Only validation checks rules about meaning that the schema cannot express: each grid
against the length of its file and its treatment zones (ISOX3001, ISOX3002), at most one grid per task and a file of
each grid's own (ISOX3006, ISOX3007), the rings of polygons (ISOX3003) and stated areas (ISOX3004, ISOX3005). It reads
every binary point file and the header of every binary TimeLog (ISOX5019, ISOX5020, ISOX5032), but no grid cells or
TimeLog records.

Validation checks the set as it is now, so it repeats what loading reported about structure, references and files,
except what only reading the source can find: preserved unknown content (ISOX1003, ISOX1004), the encoding (ISOX5001,
ISOX5007) and how the set's files were chosen (ISOX5002, ISOX5003, ISOX5005, ISOX5008). Values that cannot be read
(ISOX1001) and problems with the names of external files (ISOX5017, ISOX5018) are repeated: a save writes them back as
they were read, and reports them as it does. Only the descriptors of what reading alone finds have `IsLoadOnly` set, and
their entries in [the catalog](diagnostics.md) say so. For structure problems its locations name the same file, element
path and ID, but no line or column, since the model holds no line numbers (`TASKDATA/TASKDATA.XML
ISO11783_TaskData/CTR[1] [CTR2]` where loading said `TASKDATA/TASKDATA.XML(9,4) ISO11783_TaskData/CTR[1] [CTR2]`). To
show one list, take the validation result and add the load-only diagnostics from loading, rather than all of them: if
validation no longer reports a problem it checks, the problem was fixed, while a load-only diagnostic describes the
source as it was read:

```csharp
var loaded = await TaskDataSet.LoadAsync("TASKDATA.zip");
var set = loaded.TaskDataSet;
// ...
var validation = await set.ValidateAsync();
var all = validation.Diagnostics.Concat(loaded.Diagnostics.Where(d => d.Descriptor.IsLoadOnly)).ToList();
```

A load-only diagnostic no longer applies once its subject has changed: its element was removed, for example by a
conversion (`diagnostic.Element is { } e && !set.Contains(e)`), or the unknown content was removed (ISOX1003,
ISOX1004).

By default, IDs and references count as they were read. With `ValidationOptions.Normalize`, they count in their
canonical spelling, as a save with `SaveOptions.Normalize` writes them; then `CTR1` and `CTR01` are one ID used twice
(ISOX2002):

```csharp
var result = await set.ValidateAsync(new ValidationOptions { Normalize = true });
```

## Messages in another language

`Message` is English. To word a diagnostic yourself, look up a text of your own by `Code` and format it with
`Arguments`, in the order of the placeholders `{0}`, `{1}`, ... that the catalog lists for each code:

```csharp
var texts = new Dictionary<string, string>
{
    ["ISOX2001"] = "{0} verweist auf '{1}', das nicht existiert",
};

string Translate(Diagnostic d) =>
    texts.TryGetValue(d.Code, out var format)
        ? string.Format(CultureInfo.CurrentCulture, format, d.Arguments.ToArray())
        : d.Message;
```

Arguments are data: numbers, file names, element and attribute codes, IDs and versions. Numbers are boxed integers
of the type that holds them (`int`, `long`, `uint` or `byte`), or `double` for computed areas and percentages
(ISOX3004, ISOX3005), so format them without relying on one type. An argument that does not apply is `null`. Some
arguments are text: the element or attribute a message is about, and the reason a file cannot be read. That reason is
the library's English text for a damaged or malformed file, or the system's message, in the system's language, for a
file-system error such as a file in use.

Where the English message states an outcome or reason in words, the argument is an enum value. Word these values
yourself; each enum documents its English words:

| Enum | Used by |
|---|---|
| `FileOutcome` | ISOX5015, ISOX5016, ISOX5030: what happens to a missing or unreadable file |
| `GridZoneProblem` | ISOX3002: why a grid's treatment zone is unusable |
| `ConversionRefusal` | ISOX7004: why something cannot be converted |
| `TimeLogHeaderIssue` | ISOX5019: why a TimeLog header value is ignored |
| `ChildCountLimit` | ISOX1013: whether the count is below the minimum or above the maximum |
| `MissingFileRemedy` | ISOX5013: how to resolve a reference to a missing file |
| `PointFileFields` (in `AgriSharp.IsoXml.Model`) | ISOX1007, ISOX5029: which point value is meant |

```csharp
if (d.Descriptor == IsoXmlDiagnostics.ExternalFileMissing && d.Arguments[1] is FileOutcome outcome)
{
    var words = outcome == FileOutcome.Kept ? "wird beibehalten" : "wird weggelassen";
}
```
