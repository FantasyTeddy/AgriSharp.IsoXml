# Diagnostics

<!-- Generated from IsoXmlDiagnostics by DiagnosticCatalogTests; do not edit by hand. -->

Every problem the library finds in task data is reported as a `Diagnostic` with one of these codes, in the
`Diagnostics` of the result of loading, saving, validating or converting. The `Strict` option of each
operation throws an `IsoXmlDiagnosticsException` instead when there are errors. Codes are stable, so an
application can filter or re-rank diagnostics by code. A diagnostic's `Arguments` hold the values its
message is formatted from, in the order listed, so that an application can word it in its own language.

## Structure (ISOX1xxx)

| Code | Title | Severity |
|---|---|---|
| [ISOX1001](#isox1001) | Invalid attribute value | Error |
| [ISOX1002](#isox1002) | Undefined enumeration value | Warning |
| [ISOX1003](#isox1003) | Unknown attribute | Info |
| [ISOX1004](#isox1004) | Unknown element | Info |
| [ISOX1005](#isox1005) | Missing required attribute | Error |
| [ISOX1006](#isox1006) | Not defined in this version | Error |
| [ISOX1007](#isox1007) | Point without position | Error |
| [ISOX1008](#isox1008) | Point file layout unknown | Error |
| [ISOX1009](#isox1009) | Removed in this version | Error |
| [ISOX1010](#isox1010) | Value out of range | Error |
| [ISOX1011](#isox1011) | Text too long | Error |
| [ISOX1012](#isox1012) | Value does not match pattern | Error |
| [ISOX1013](#isox1013) | Child element count | Error |

### ISOX1001

**Invalid attribute value**: Error, category Structure, `IsoXmlDiagnostics.InvalidAttributeValue`

An attribute value cannot be parsed as its type. The raw text is kept and written again. Reported where it is read, and while the text is kept, on every save and by `TaskDataSet.ValidateAsync`; a strict save (`SaveOptions.Strict`) refuses it. Setting the property replaces the text.

Message: `The value '{0}' of {1} is not a valid {2}; the original text is kept`

Arguments:

- `{0}` the value as written
- `{1}` the attribute: the class and property name, then the element code and attribute name in parentheses, e.g. `IsoTask.Status (TSK.G)`
- `{2}` the type expected, as text (a schema type name such as `unsignedShort`, or a description of the value)

### ISOX1002

**Undefined enumeration value**: Warning, category Structure, `IsoXmlDiagnostics.UndefinedEnumValue`

An enumeration value that the standard does not define. Reported where it is read, on every save and by `TaskDataSet.ValidateAsync`, also for a value set in code. The value is kept.

Message: `The value '{0}' of {1} is not defined by the standard; it is kept as is`

Arguments:

- `{0}` the value as written
- `{1}` the attribute, e.g. `IsoTask.Status (TSK.G)`

### ISOX1003

**Unknown attribute**: Info, category Structure, `IsoXmlDiagnostics.UnknownAttribute`

An attribute that the standard does not define, e.g. proprietary data. It is preserved.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `Unknown attribute '{0}' on element {1} is preserved`

Arguments:

- `{0}` the attribute's name as written
- `{1}` the element code

### ISOX1004

**Unknown element**: Info, category Structure, `IsoXmlDiagnostics.UnknownElement`

An element that the standard does not define here, e.g. proprietary data. It is preserved.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `Unknown element '{0}' in {1} is preserved`

Arguments:

- `{0}` the element's name as written
- `{1}` the code of the element it is in

### ISOX1005

**Missing required attribute**: Error, category Structure, `IsoXmlDiagnostics.MissingRequiredAttribute`

A required attribute has no value.

Message: `Required attribute {0} has no value`

Arguments:

- `{0}` the attribute: the class and property name, then the element code and attribute name in parentheses, e.g. `IsoTask.Status (TSK.G)`

### ISOX1006

**Not defined in this version**: Error, category Structure, `IsoXmlDiagnostics.NotDefinedInVersion`

An element, attribute or value does not exist in the target version. Reported on every save and by `TaskDataSet.ValidateAsync`, for the version the set is written in; loading does not report it, so a file can load with `LoadOptions.Strict` and then fail a strict save.

Message: `{0} is not defined in ISOXML version {1} (introduced in version {2})`

Arguments:

- `{0}` what is not defined (an element, attribute or value, as text)
- `{1}` the version
- `{2}` the version that introduced it

### ISOX1007

**Point without position**: Error, category Structure, `IsoXmlDiagnostics.PointWithoutPosition`

A point has no readable position: its latitude or longitude is missing, invalid, or empty without a binary point file that holds it. Reported by `TaskDataSet.ReadPointsAsync` and `TaskDataSet.ReadRegionAsync`, which leave the point out, and by `TaskDataSet.ConvertAsync` and `TaskDataSet.PreviewConversionAsync` when converting to version 3, for point lists that name a binary point file. `TaskDataSet.ValidateAsync` reports the missing or invalid attribute itself.

Message: `{0} has no readable {1} and is left out, with the points of its file if it names one`

Arguments:

- `{0}` the point (code and ID)
- `{1}` the value it lacks: `PointFileFields.Latitude` or `PointFileFields.Longitude`

### ISOX1008

**Point file layout unknown**: Error, category Structure, `IsoXmlDiagnostics.PointFileLayoutUnknown`

A point names a binary point file but writes no attribute empty, so what the file holds is unknown. Reported by `TaskDataSet.ReadPointsAsync` and `TaskDataSet.ReadRegionAsync`, which leave the point and the points of its file out, by `TaskDataSet.ValidateAsync` for every such point, and by `TaskDataSet.ConvertAsync` and `TaskDataSet.PreviewConversionAsync` when converting to version 3, for point lists that name a binary point file.

Message: `{0} names the point file '{1}' but writes no attribute empty, so what the file holds is unknown; the point and the points of its file are left out`

Arguments:

- `{0}` the point (code and ID)
- `{1}` the name of the point file

### ISOX1009

**Removed in this version**: Error, category Structure, `IsoXmlDiagnostics.RemovedInVersion`

A value does not exist any more in the target version. Reported on every save and by `TaskDataSet.ValidateAsync`, for the version the set is written in; loading does not report it.

Message: `{0} is not defined in ISOXML version {1} (only up to version {2})`

Arguments:

- `{0}` what is not defined (an element, attribute or value, as text)
- `{1}` the version
- `{2}` the last version that defines it

### ISOX1010

**Value out of range**: Error, category Structure, `IsoXmlDiagnostics.ValueOutOfRange`

A number is outside the range the schema allows, e.g. a latitude of 95 or a colour of 255. Numbers are compared in the unit of the file (a duration in its seconds or milliseconds, a GPS date in days since 1980-01-01), which the message names; a decimal is checked as it is written: rounded to its fraction digits, unless a save keeps the text that was read (without Normalize). The ranges of version 4 apply; where version 3 allows less, the values it does not define are reported as not defined in the version on save. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`; the value is kept and written.

Message: `The value {1} of {0} is out of range; the schema allows {2} to {3}{4}`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the value
- `{2} and {3}` the smallest and largest value allowed
- `{4}` the unit in parentheses after a space, or empty

### ISOX1011

**Text too long**: Error, category Structure, `IsoXmlDiagnostics.TextTooLong`

A text is longer than the schema allows, counted in characters. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`; the text is kept and written.

Message: `The value of {0} has {1} characters; the schema allows at most {2}`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the number of characters
- `{2}` the most allowed

### ISOX1012

**Value does not match pattern**: Error, category Structure, `IsoXmlDiagnostics.PatternMismatch`

A value does not match the schema's pattern, e.g. a TimeLog file name that is not `TLG` and five digits. Where the schema's type is an identifier (`xs:ID`), leading and trailing white space is ignored, as the schema does. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`; the value is kept and written.

Message: `The value '{1}' of {0} does not match the schema's pattern {2}`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the value
- `{2}` the schema's pattern

### ISOX1013

**Child element count**: Error, category Structure, `IsoXmlDiagnostics.ChildCount`

An element has fewer or more child elements of a kind than the version's schema allows, e.g. a line string without points (version 3 needs two). Reported when loading, on every save and by `TaskDataSet.ValidateAsync`; the children are kept and written.

Message: `{0} has {1} {2} element(s); ISOXML version {4} allows {3}`

Arguments:

- `{0}` the element code
- `{1}` the number of children
- `{2}` their code
- `{3}` the limit broken (`ChildCountLimit`)
- `{4}` the version
- `{5}` the limit

## References (ISOX2xxx)

| Code | Title | Severity |
|---|---|---|
| [ISOX2001](#isox2001) | Unresolved reference | Error |
| [ISOX2002](#isox2002) | Duplicate ID | Error |
| [ISOX2003](#isox2003) | Reference to wrong element type | Error |
| [ISOX2004](#isox2004) | Referenced element has no ID | Error |
| [ISOX2005](#isox2005) | IDs differ only in spelling | Warning |
| [ISOX2006](#isox2006) | Reference matches only numerically | Warning |
| [ISOX2007](#isox2007) | Unresolved object ID | Error |
| [ISOX2008](#isox2008) | Reference to wrong object type | Error |
| [ISOX2009](#isox2009) | Duplicate object ID | Error |
| [ISOX2010](#isox2010) | Device element cycle | Error |
| [ISOX2011](#isox2011) | Grid cell names a missing treatment zone | Error |
| [ISOX2012](#isox2012) | Duplicate treatment zone code | Error |
| [ISOX2013](#isox2013) | Reference to an element outside the set | Error |

### ISOX2001

**Unresolved reference**: Error, category Reference, `IsoXmlDiagnostics.UnresolvedReference`

A reference points to an ID that does not exist. The ID is kept and written. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`, also for references into an external file that is missing or cannot be read: its elements are not part of the set, even where the file itself is kept.

Message: `{0} references '{1}', which does not exist`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the ID referenced

### ISOX2002

**Duplicate ID**: Error, category Reference, `IsoXmlDiagnostics.DuplicateId`

Two elements have the same ID. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`, where IDs count as they are written: with `SaveOptions.Normalize`, `CTR1` and `CTR01` are the same ID, and a reference to the later element is read back as one to the first.

Message: `The ID '{0}' is used more than once; references resolve to the first element`

Arguments:

- `{0}` the ID

### ISOX2003

**Reference to wrong element type**: Error, category Reference, `IsoXmlDiagnostics.ReferenceTypeMismatch`

A reference points to an element of the wrong type. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`.

Message: `{0} references '{1}', which is a {2}, not a {3}`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the ID referenced
- `{2}` the code of the element that has it
- `{3}` the code expected

### ISOX2004

**Referenced element has no ID**: Error, category Reference, `IsoXmlDiagnostics.ReferenceTargetWithoutId`

A reference points to an element that has no ID yet. Reported on save and by `TaskDataSet.ValidateAsync`; nothing is written for it.

Message: `{0} references an element that has no ID`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`

### ISOX2005

**IDs differ only in spelling**: Warning, category Reference, `IsoXmlDiagnostics.IdsDifferOnlyInSpelling`

Two IDs are spelled differently but have the same number, e.g. `CTR1` and `CTR01`. Reported when loading, by `TaskDataSet.ValidateAsync` and on every save without `SaveOptions.Normalize` (which makes them one ID, ISOX2002).

Message: `The IDs '{0}' and '{1}' have the same number; references that match only numerically resolve to '{1}'`

Arguments:

- `{0} and {1}` the two IDs; references resolve to {1}

### ISOX2006

**Reference matches only numerically**: Warning, category Reference, `IsoXmlDiagnostics.ReferenceMatchedNumerically`

A reference matches an ID only numerically, e.g. `CTR01` referencing `CTR1`. It is resolved, but software that compares IDs as text would treat it as broken. Reported when loading, by `TaskDataSet.ValidateAsync` and on every save without `SaveOptions.Normalize`, which writes the target's spelling.

Message: `{0} references '{1}', which matches '{2}' only numerically`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the ID as written
- `{2}` the ID it matches

### ISOX2007

**Unresolved object ID**: Error, category Reference, `IsoXmlDiagnostics.UnresolvedObjectId`

A reference by object ID within a device points to an object that does not exist. Reported by loading, validation and saving, and by `IsoDevice.GetElementTree`. The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).

Message: `{0} references object ID {1}, which does not exist in {2}`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the object ID
- `{2}` the device (code and ID)

### ISOX2008

**Reference to wrong object type**: Error, category Reference, `IsoXmlDiagnostics.ObjectTypeMismatch`

A reference by object ID within a device points to an object of the wrong type. Reported by loading, validation and saving, and by `IsoDevice.GetElementTree`. The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).

Message: `{0} references object ID {1}, which in {2} is a {3}, not a {4}`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the object ID
- `{2}` the device (code and ID)
- `{3}` the code of the object found
- `{4}` the code expected (several separated by `/`)

### ISOX2009

**Duplicate object ID**: Error, category Reference, `IsoXmlDiagnostics.DuplicateObjectId`

Two objects of a device have the same object ID. The first object keeps it, taking the lists in the order device elements, properties, process data, value presentations. Reported by loading, validation and saving, and by `IsoDevice.GetElementTree`. The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).

Message: `The object ID {0} is used more than once in {1}; references resolve to the first object`

Arguments:

- `{0}` the object ID
- `{1}` the device (code and ID)

### ISOX2010

**Device element cycle**: Error, category Reference, `IsoXmlDiagnostics.DeviceElementCycle`

Device elements whose parents form a cycle; reported once per cycle, at the element where the tree cuts it. Reported by loading, validation and saving, and by `IsoDevice.GetElementTree`. The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).

Message: `{0} closes a cycle of parent object IDs in {1}; the element tree treats it as a top-level element`

Arguments:

- `{0}` the device element (code and ID)
- `{1}` the device (code and ID)

### ISOX2011

**Grid cell names a missing treatment zone**: Error, category Reference, `IsoXmlDiagnostics.GridCellZoneMissing`

Cells of a grid of type 1 name a treatment zone code that no zone of the task has; reported once per code. Reported by `TaskDataSet.ReadGridCellsAsync`.

Message: `{0} cells name the treatment zone {1}, which {2} does not have; the first is at row {3}, column {4}`

Arguments:

- `{0}` the number of cells
- `{1}` the zone code
- `{2}` the task (code and ID)
- `{3} and {4}` the row and column of the first cell

### ISOX2012

**Duplicate treatment zone code**: Error, category Reference, `IsoXmlDiagnostics.DuplicateTreatmentZoneCode`

Several treatment zones of a task have the same code, so the code names none of them: cells of a grid of type 1 with it have no zone, and a grid of type 2 with it as template code cannot be read. Reported by `TaskDataSet.ReadGridCellsAsync`, and by `TaskDataSet.ValidateAsync` for tasks with grids; saving does not report it.

Message: `The treatment zone code {0} is used more than once in {1}; grid cells with it name no zone`

Arguments:

- `{0}` the zone code
- `{1}` the task (code and ID)

### ISOX2013

**Reference to an element outside the set**: Error, category Reference, `IsoXmlDiagnostics.ReferenceOutsideSet`

A reference points to an element that is not part of the set being saved: it was removed from the set, or belongs to another set. The element's ID is written, so the saved reference names no element, or another one with the same ID. Reported on save and by `TaskDataSet.ValidateAsync`; add the element to the set or change the reference.

Message: `{0} references the {1} '{2}', which is not part of the set (removed, or from another set); its ID is written`

Arguments:

- `{0}` the attribute, e.g. `IsoTask.Status (TSK.G)`
- `{1}` the code of the element referenced
- `{2}` the ID written

## Semantics (ISOX3xxx)

| Code | Title | Severity |
|---|---|---|
| [ISOX3001](#isox3001) | Grid file size differs from layout | Error |
| [ISOX3002](#isox3002) | Grid zone unusable | Error |
| [ISOX3003](#isox3003) | Ring of too few positions | Warning |
| [ISOX3004](#isox3004) | Stated area differs from computed | Warning |
| [ISOX3005](#isox3005) | Stated area is 0 | Info |
| [ISOX3006](#isox3006) | Task with more than one grid | Error |
| [ISOX3007](#isox3007) | Grid file named by another element | Error |

### ISOX3001

**Grid file size differs from layout**: Error, category Semantic, `IsoXmlDiagnostics.GridFileSizeMismatch`

A grid's binary file is not rows × columns × the size of a cell long (1 byte for grid type 1, 4 bytes per process data variable of the grid's treatment zone for grid type 2), so its cells cannot all be read, or bytes after them are not read. Reported by `TaskDataSet.ValidateAsync`, at the grid; reading the cells refuses a file that is too short and reports one that is too long (`IsoXmlDiagnostics.GridFileTooLong`, at the file).

Message: `The grid file '{0}' has {1} bytes; {2} rows × {3} columns of {4} bytes need {5}`

Arguments:

- `{0}` the grid file
- `{1}` its length in bytes
- `{2}` the rows
- `{3}` the columns
- `{4}` the bytes of a cell
- `{5}` the length they need

### ISOX3002

**Grid zone unusable**: Error, category Semantic, `IsoXmlDiagnostics.GridZoneUnusable`

A grid of type 1 is in a task without treatment zones, so its cells name zones that do not exist; or a grid of type 2 names no treatment zone, one its task does not have, or one without process data variables. Either way its cells hold no values that can be read. Reported by `TaskDataSet.ValidateAsync`; reading the cells refuses a grid of type 2 and reports the zones a grid of type 1 names (`IsoXmlDiagnostics.GridCellZoneMissing`). A zone code that several zones have is `IsoXmlDiagnostics.DuplicateTreatmentZoneCode`.

Message: `{0} is of type {1}, but {2}, so its cells hold no values`

Arguments:

- `{0}` the grid and its task (codes and ID)
- `{1}` the grid type
- `{2}` the problem (`GridZoneProblem`)
- `{3}` the zone code, or `null` if the grid names none

### ISOX3003

**Ring of too few positions**: Warning, category Semantic, `IsoXmlDiagnostics.RingTooFewPositions`

A ring of a region (a line string of type `IsoLineStringType.PolygonExterior` or `IsoLineStringType.PolygonInterior`) has fewer than three different readable positions, so it encloses no area. Reported by `TaskDataSet.ReadRegionAsync`, which keeps the ring, and by `TaskDataSet.ValidateAsync` for the rings of every polygon.

Message: `{0} is a ring of {1} different positions; it needs at least 3 to enclose an area`

Arguments:

- `{0}` the line string (code and ID)
- `{1}` the number of different positions

### ISOX3004

**Stated area differs from computed**: Warning, category Semantic, `IsoXmlDiagnostics.StatedAreaDiffers`

The area a partfield or polygon states differs by more than 1 % from the area of its rings on the WGS 84 ellipsoid (`GeoMeasure`): for a polygon, its own outer rings less its holes; for a partfield, those of all its `IsoPolygonType.PartfieldBoundary` polygons, as `TaskDataSet.ReadRegionAsync` reads them. The standard says neither how the area is computed nor its unit; the exports of the implementations we know state it in square metres, within 0.1 %. A polygon that holds an outer ring whose hole lies in another polygon is compared without the hole. Reported by `TaskDataSet.ValidateAsync`; not for an element without rings, with a ring whose positions cannot all be read, or whose rings enclose no area.

Message: `{0} is {1} m², {2:0.0' % more';0.0' % less'} than the {3:0} m² of its rings`

Arguments:

- `{0}` the attribute and the element's ID
- `{1}` the stated area
- `{2}` the difference in percent of the computed area (positive when the stated area is larger)
- `{3}` the computed area, rounded to square metres

### ISOX3005

**Stated area is 0**: Info, category Semantic, `IsoXmlDiagnostics.StatedAreaZero`

A partfield or polygon states an area of 0, though its rings enclose an area. The standard gives 0 no special meaning; some writers we know (e.g. guidance-planning exports) state 0 when they do not know the area. Reported by `TaskDataSet.ValidateAsync`, with the computed area, under the same conditions as `IsoXmlDiagnostics.StatedAreaDiffers`.

Message: `{0} is 0, but its rings enclose {1:0} m²; some writers state 0 when they do not know the area`

Arguments:

- `{0}` the attribute and the element's ID
- `{1}` the computed area, rounded to square metres

### ISOX3006

**Task with more than one grid**: Error, category Semantic, `IsoXmlDiagnostics.TaskHasSeveralGrids`

A task has more than one grid, though a task has at most one (ISO 11783-10, Annex D.27). Reported by `TaskDataSet.ValidateAsync` at each grid after the first; `TaskDataSet.SetGridCells` refuses to add a second one.

Message: `{0} is one of {2} grids of {1}; a task has at most one`

Arguments:

- `{0}` the grid
- `{1}` the task (code and ID)
- `{2}` the number of its grids

### ISOX3007

**Grid file named by another element**: Error, category Semantic, `IsoXmlDiagnostics.GridFileShared`

The binary file of a grid is also named by another element, though each grid has a file of its own, whose name is unique in the set (ISO 11783-10, Annex D.27). Reported by `TaskDataSet.ValidateAsync` at each such grid, naming the first other element; `TaskDataSet.SetGridCells` refuses to store cells in such a file.

Message: `The grid file '{0}' of {1} is also named by {2}; each grid has a file of its own`

Arguments:

- `{0}` the file name
- `{1}` the grid and its task
- `{2}` the other element

## Files (ISOX5xxx)

| Code | Title | Severity |
|---|---|---|
| [ISOX5001](#isox5001) | Not encoded as UTF-8 | Info |
| [ISOX5002](#isox5002) | More than one TASKDATA.XML | Warning |
| [ISOX5003](#isox5003) | Subfolder is not part of the set | Warning |
| [ISOX5004](#isox5004) | File not available | Error |
| [ISOX5005](#isox5005) | File names differ only in case | Warning |
| [ISOX5006](#isox5006) | Not valid UTF-8 | Error |
| [ISOX5007](#isox5007) | Damaged UTF-8 read with the given encoding | Warning |
| [ISOX5008](#isox5008) | Files next to a single TASKDATA.XML are not part of the set | Warning |
| [ISOX5010](#isox5010) | Files not saved with a single XML file | Error |
| [ISOX5011](#isox5011) | Unavailable file kept unchanged | Warning |
| [ISOX5012](#isox5012) | Leftover file not removed | Warning |
| [ISOX5013](#isox5013) | Referenced file missing | Error |
| [ISOX5014](#isox5014) | Stated file length differs | Warning |
| [ISOX5015](#isox5015) | External file missing | Error |
| [ISOX5016](#isox5016) | External file unreadable | Error |
| [ISOX5017](#isox5017) | External file referenced again | Warning |
| [ISOX5018](#isox5018) | Invalid external file name | Error |
| [ISOX5019](#isox5019) | TimeLog header value ignored | Warning |
| [ISOX5020](#isox5020) | Invalid TimeLog value definition | Error |
| [ISOX5021](#isox5021) | TimeLog bytes skipped | Warning |
| [ISOX5022](#isox5022) | TimeLog records with the same time | Info |
| [ISOX5023](#isox5023) | TimeLog records with an earlier time | Warning |
| [ISOX5024](#isox5024) | TimeLog truncated | Warning |
| [ISOX5025](#isox5025) | TimeLog value index not in the header | Warning |
| [ISOX5026](#isox5026) | TimeLog end not read | Warning |
| [ISOX5027](#isox5027) | Grid file too long | Error |
| [ISOX5028](#isox5028) | Point file ends within a point | Error |
| [ISOX5029](#isox5029) | Point file value out of range | Warning |
| [ISOX5030](#isox5030) | Link list unreadable | Error |
| [ISOX5031](#isox5031) | Point file not read | Error |
| [ISOX5032](#isox5032) | TimeLog header not read | Error |
| [ISOX5033](#isox5033) | File not named | Warning |
| [ISOX5034](#isox5034) | TimeLog header not followed | Warning |

### ISOX5001

**Not encoded as UTF-8**: Info, category Files, `IsoXmlDiagnostics.NonUtf8Encoding`

An XML file is not encoded as UTF-8. Secondary sources say the standard requires UTF-8; the schemas do not say. It is read with the encoding it declares (or with `LoadOptions.Encoding`) and written as UTF-8.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `The file is encoded as {0}, not UTF-8; it is read as {0} and will be written as UTF-8`

Arguments:

- `{0}` the name of the encoding

### ISOX5002

**More than one TASKDATA.XML**: Warning, category Files, `IsoXmlDiagnostics.MultipleTaskDataFiles`

The source contains more than one `TASKDATA.XML`; the one closest to the root is used.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `{0} files are named TASKDATA.XML; '{1}' is used`

Arguments:

- `{0}` the number of files
- `{1}` the path of the one used

### ISOX5003

**Subfolder is not part of the set**: Warning, category Files, `IsoXmlDiagnostics.SubfolderNotPartOfSet`

A folder next to `TASKDATA.XML`. The schemas name files by bare names without a folder, so the files the task data names lie next to `TASKDATA.XML`; subfolders are not part of the set and are not saved with it.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `The folder '{0}' next to TASKDATA.XML is not part of the set and is not saved with it`

Arguments:

- `{0}` the folder's path

### ISOX5004

**File not available**: Error, category Files, `IsoXmlDiagnostics.FileUnavailable`

A file of the set cannot be used, e.g. because it exceeds a size limit or is damaged. It is left out when the set is saved, except over the set's own source, where it is kept unchanged (`IsoXmlDiagnostics.UnavailableFileKept`). Give it new content or remove it with `TaskDataSet.Files` to resolve this. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`; for a TimeLog header also by `TaskDataSet.ReadTimeLogHeadersAsync`.

Message: `The file '{0}' is not available and is left out of the set: {1}`

Arguments:

- `{0}` the file's path
- `{1}` why, as text (`TaskDataSetFile.UnavailableReason`)

### ISOX5005

**File names differ only in case**: Warning, category Files, `IsoXmlDiagnostics.FileNamesDifferOnlyInCase`

Two files next to `TASKDATA.XML` have names that differ only in case. File names in task data are matched ignoring case, so only the first is part of the set.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `The file '{0}' differs from '{1}' only in case; only '{1}' is part of the set`

Arguments:

- `{0}` the file's path
- `{1}` the path of the file that is part of the set

### ISOX5006

**Not valid UTF-8**: Error, category Files, `IsoXmlDiagnostics.InvalidUtf8`

An XML file that states no encoding or claims UTF-8 is not valid UTF-8. The encoding is not guessed: each invalid place is replaced by U+FFFD, which a save writes permanently, so every save of the set reports this again. Set `LoadOptions.Encoding` if the file's real encoding is known.

Message: `The file '{0}' is not valid UTF-8 in {1} place(s), the first at byte {2}; each was replaced by U+FFFD, which saving writes permanently. If the file's encoding is known, load it with LoadOptions.Encoding set to it`

Arguments:

- `{0}` the file's path
- `{1}` the number of places
- `{2}` the byte offset of the first

### ISOX5007

**Damaged UTF-8 read with the given encoding**: Warning, category Files, `IsoXmlDiagnostics.DamagedUtf8ReadWithEncoding`

A file read with `LoadOptions.Encoding` also contains valid multi-byte UTF-8 sequences, which text in an 8-bit encoding practically never does. It is most likely damaged UTF-8, and its accented letters may now be garbled.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `The file '{0}' looks like damaged UTF-8 (first invalid byte at {1}), but is read as {2} as LoadOptions.Encoding specifies`

Arguments:

- `{0}` the file's path
- `{1}` the byte offset of the first invalid byte
- `{2}` the name of the encoding used

### ISOX5008

**Files next to a single TASKDATA.XML are not part of the set**: Warning, category Files, `IsoXmlDiagnostics.FilesNextToSingleTaskData`

A single XML file (usually `TASKDATA.XML`) was loaded by its path and files lie next to it that it does not reference. They are not part of the set (only the files it references are: those of its TimeLogs, grids, binary point files and attached files, the link list among them, and its external files), so saving the set elsewhere leaves them behind. Load the folder to include them.

Only loading reports it; validation cannot repeat it (`IsLoadOnly`).

Message: `{0} file(s) next to '{1}' are not referenced by it, so they are not part of the set and are not saved with it elsewhere; load the folder to include them`

Arguments:

- `{0}` the number of files
- `{1}` the path of the XML file

### ISOX5010

**Files not saved with a single XML file**: Error, category Files, `IsoXmlDiagnostics.FilesNotSavedWithXml`

The set is saved as a single XML file, but it has other files, e.g. binary log data or the link list. They are not written, so the saved set is incomplete. Save as a folder or zip file to keep them.

Message: `{0} file(s) of the set are not saved, because only the XML file is written; save as a folder or zip file to keep them`

Arguments:

- `{0}` the number of files

### ISOX5011

**Unavailable file kept unchanged**: Warning, category Files, `IsoXmlDiagnostics.UnavailableFileKept`

A file that is not available to the set (see `IsoXmlDiagnostics.FileUnavailable`) is kept unchanged, because the set is saved over the folder or zip file it was loaded from. Nothing is lost, but the file is still not part of the set. Remove it with `TaskDataSetFiles.Remove` to delete it there.

Message: `The file '{0}' is not available to the set ({1}); it is kept unchanged where the set is saved`

Arguments:

- `{0}` the file's path
- `{1}` why, as text (`TaskDataSetFile.UnavailableReason`)

### ISOX5012

**Leftover file not removed**: Warning, category Files, `IsoXmlDiagnostics.LeftoverFileNotRemoved`

A file in the folder the set was saved to could not be removed: a file of the previous set there that the new set does not contain, or a file removed from the set with `TaskDataSetFiles.Remove`. The set is saved; the leftover file will be read as part of it when the folder is loaded, so remove it.

Message: `The file '{0}' could not be removed from the folder ({1}); it will be read as part of the set when the folder is loaded`

Arguments:

- `{0}` the file's name
- `{1}` why, as the system gives it

### ISOX5013

**Referenced file missing**: Error, category Files, `IsoXmlDiagnostics.ReferencedFileMissing`

An element references a file that the set does not contain, e.g. a TimeLog whose `.BIN` file is missing. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`, since the saved set is incomplete; for a TimeLog header also by `TaskDataSet.ReadTimeLogHeadersAsync`. Add the file with `TaskDataSetFiles.Set`, or remove the element.

Message: `{0} references the file '{1}', which the set does not contain; {2}`

Arguments:

- `{0}` the element (code and ID)
- `{1}` the file name
- `{2}` what to do (`MissingFileRemedy`)
- `{3}` why the name cannot be used, as text, or `null`

### ISOX5014

**Stated file length differs**: Warning, category Files, `IsoXmlDiagnostics.FileLengthMismatch`

An element states a file length that differs from the length of the file, which may be damaged or replaced. Reported when loading and by `TaskDataSet.ValidateAsync`. Saving sets the stated length to the actual one, unless it is longer than an attribute can state.

Message: `{0} states a length of {1} bytes for '{2}', but the file has {3} bytes; saving states the actual length, if it is at most 4294967294 bytes`

Arguments:

- `{0}` the element (code and ID)
- `{1}` the length it states
- `{2}` the file's path
- `{3}` the file's length

### ISOX5015

**External file missing**: Error, category Files, `IsoXmlDiagnostics.ExternalFileMissing`

`TASKDATA.XML` references an external file (`XFR`) that the set does not contain, so the elements it holds are missing. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`. The reference is kept, except where the set is merged into `TASKDATA.XML` (`ExternalFilesMode.Merge`, or a single XML file). Remove the reference with `TaskDataSet.RemoveExternalFile`.

Message: `XFR references the external file '{0}', which the set does not contain; the elements it holds are missing, and the reference is {1}`

Arguments:

- `{0}` the file name
- `{1}` what happens to the reference (`FileOutcome`)

### ISOX5016

**External file unreadable**: Error, category Files, `IsoXmlDiagnostics.ExternalFileUnreadable`

An external file cannot be read, e.g. because it is not well-formed XML or exceeds `LoadOptions.MaxXmlFileSize`, so its elements are not part of the model. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`. Saving back to where the set was loaded from keeps the file and its reference unchanged; saving elsewhere copies the file unchanged if it can still be read as bytes; a save that merges the set into `TASKDATA.XML` leaves out the file and its reference. Remove it with `TaskDataSet.RemoveExternalFile`.

Message: `The external file '{0}' cannot be read ({1}); its elements are missing, and it is {2}`

Arguments:

- `{0}` the file name
- `{1}` why, as the system or the reader gives it
- `{2}` what happens to the file (`FileOutcome`); a reference to a file left out of a save is left out too

### ISOX5017

**External file referenced again**: Warning, category Files, `IsoXmlDiagnostics.DuplicateExternalFileReference`

`TASKDATA.XML` references the same external file more than once; it is read once, and each reference is kept. Reported where it is read, and on every save that writes the references and by `TaskDataSet.ValidateAsync`.

Message: `XFR references the external file '{0}' again; it is read once`

Arguments:

- `{0}` the file name

### ISOX5018

**Invalid external file name**: Error, category Files, `IsoXmlDiagnostics.InvalidExternalFileName`

An external file reference (`XFR`) gives a name that is not an external file name (a type code such as `TSK` and five digits), and the reference is kept as it is. A file named for an element that only `TASKDATA.XML` may hold (`AFE00000`, `TCC00000`), as real sets have them, is read all the same; `TaskDataSet.RemoveExternalFile` then places its elements in `TASKDATA.XML` and removes the reference. For any other name no file is read, and the reference cannot be changed or removed; only a merging or single-XML save leaves it out. Reported where it is read, and on every save that writes the reference and by `TaskDataSet.ValidateAsync`; a strict save (`SaveOptions.Strict`) refuses it.

Message: `XFR names the external file '{0}', which is not a valid external file name; the reference is kept as it is`

Arguments:

- `{0}` the name as written

### ISOX5019

**TimeLog header value ignored**: Warning, category Files, `IsoXmlDiagnostics.TimeLogHeaderValueIgnored`

A TimeLog header gives something that does not describe its records, e.g. a fixed value for a DLV or a second PTN. It is ignored; the records are read without it. The schema allows two PTN elements without saying how a second one applies; as isoxml-go and ADAPT's ISOv4Plugin do, only the first is used. Reported by `TaskDataSet.OpenTimeLogAsync` and `TaskDataSet.ValidateAsync`.

Message: `In the TimeLog header '{0}', {1} is ignored: {2}`

Arguments:

- `{0}` the header file
- `{1}` what is ignored, as text (an attribute or element with its value as written, the path of a further PTN, or the DLVs from the first a record cannot refer to)
- `{2}` why (`TimeLogHeaderIssue`)
- `{3}` the number of values a record can refer to, for `TimeLogHeaderIssue.BeyondMaximumValues`, else `null`

### ISOX5020

**Invalid TimeLog value definition**: Error, category Files, `IsoXmlDiagnostics.InvalidTimeLogValueDefinition`

A DLV of a TimeLog header has an attribute that is missing or not valid, e.g. a DDI that is not four hexadecimal digits. The DLV keeps its index, so the other values are read correctly; this value lacks the attribute. Reported by `TaskDataSet.OpenTimeLogAsync` and `TaskDataSet.ValidateAsync`.

Message: `In the TimeLog header '{0}', DLV {1} has no valid {2} ('{3}'); its values are read without it`

Arguments:

- `{0}` the header file
- `{1}` the index of the DLV
- `{2}` the attribute
- `{3}` the value as written

### ISOX5021

**TimeLog bytes skipped**: Warning, category Files, `IsoXmlDiagnostics.TimeLogBytesSkipped`

In a TimeLog's binary file, damaged bytes were skipped before records (see `TimeLogIssue.SkippedBytes`). Reported once per reading, for all such records.

Message: `In the TimeLog '{0}', records with damaged bytes skipped before them: {1}, skipped bytes: {2}; the first such record is at byte {3}`

Arguments:

- `{0}` the TimeLog
- `{1}` the number of records
- `{2}` the number of bytes skipped
- `{3}` the byte offset of the first record

### ISOX5022

**TimeLog records with the same time**: Info, category Files, `IsoXmlDiagnostics.TimeLogSameTime`

In a TimeLog's binary file, records have the same time as the record before them (see `TimeLogIssue.SameTime`). Reported once per reading, for all such records.

Message: `In the TimeLog '{0}', records with the same time as the record before them: {1}; the first is at byte {2}`

Arguments:

- `{0}` the TimeLog
- `{1}` the number of records
- `{2}` the byte offset of the first

### ISOX5023

**TimeLog records with an earlier time**: Warning, category Files, `IsoXmlDiagnostics.TimeLogEarlierTime`

In a TimeLog's binary file, records have an earlier time than the record before them, on the same day (see `TimeLogIssue.EarlierTime`). Reported once per reading, for all such records.

Message: `In the TimeLog '{0}', records with an earlier time than the record before them: {1}; the first is at byte {2}`

Arguments:

- `{0}` the TimeLog
- `{1}` the number of records
- `{2}` the byte offset of the first

### ISOX5024

**TimeLog truncated**: Warning, category Files, `IsoXmlDiagnostics.TimeLogTruncated`

A TimeLog's binary file ends inside a record (see `TimeLogIssue.Truncated`).

Message: `The TimeLog '{0}' ends inside the record at byte {1}; the record holds what could be read`

Arguments:

- `{0}` the TimeLog
- `{1}` the byte offset of the record

### ISOX5025

**TimeLog value index not in the header**: Warning, category Files, `IsoXmlDiagnostics.TimeLogInvalidValueIndex`

In a TimeLog's binary file, records refer to values the header does not define (see `TimeLogIssue.InvalidValueIndex`). Reported once per reading, for all such records.

Message: `In the TimeLog '{0}', records that refer to a value the header does not define, losing their later values: {1}; the first is at byte {2}`

Arguments:

- `{0}` the TimeLog
- `{1}` the number of records
- `{2}` the byte offset of the first

### ISOX5026

**TimeLog end not read**: Warning, category Files, `IsoXmlDiagnostics.TimeLogUnreadBytes`

The end of a TimeLog's binary file holds no readable record (see `TimeLogReader.UnreadBytes`).

Message: `The TimeLog '{0}' ends with bytes that hold no readable record and were not read: {1}`

Arguments:

- `{0}` the TimeLog
- `{1}` the number of bytes

### ISOX5027

**Grid file too long**: Error, category Files, `IsoXmlDiagnostics.GridFileTooLong`

A grid's binary file is longer than its rows × columns × cell size; the cells are read, the bytes after them are not. Reported by `TaskDataSet.ReadGridCellsAsync`.

Message: `The grid file '{0}' has {1} bytes; {2} rows × {3} columns of {4} bytes need {5}, and the {6} bytes after them are not read`

Arguments:

- `{0}` the grid file
- `{1}` its length in bytes
- `{2}` the rows
- `{3}` the columns
- `{4}` the bytes of a cell
- `{5}` the length they need
- `{6}` the bytes not read

### ISOX5028

**Point file ends within a point**: Error, category Files, `IsoXmlDiagnostics.PointFileTruncated`

A binary point file ends within a point; the whole points are read, the bytes after them are not. Reported by `TaskDataSet.ReadPointsAsync` and `TaskDataSet.ReadPointFileAsync`, and by `TaskDataSet.ValidateAsync` for every point file.

Message: `The point file '{0}' has {1} bytes, which is not a whole number of {2}-byte points; the {3} bytes after the last whole point are not read`

Arguments:

- `{0}` the point file
- `{1}` its length in bytes
- `{2}` the bytes of a point
- `{3}` the bytes not read

### ISOX5029

**Point file value out of range**: Warning, category Files, `IsoXmlDiagnostics.PointFileValueOutOfRange`

Points of a binary point file hold a value outside the schema's range, e.g. an undefined type or a colour of 255; the values are kept as read, and storing them again with `TaskDataSet.SetPointFile` is refused until they are corrected. Reported once per value by `TaskDataSet.ReadPointsAsync` and `TaskDataSet.ReadPointFileAsync`, and by `TaskDataSet.ValidateAsync` for every point file.

Message: `In the point file '{0}', {1} points hold a value outside the schema's range (the {2} must be from {4} to {5}); the values are kept as read; the first is the point at index {3} of the points read`

Arguments:

- `{0}` the point file
- `{1}` the number of points
- `{2}` the value (`PointFileFields`)
- `{3}` the index of the first point
- `{4} and {5}` the smallest and largest value allowed

### ISOX5030

**Link list unreadable**: Error, category Files, `IsoXmlDiagnostics.LinkListUnreadable`

The link list (`LINKLIST.XML`) cannot be read, e.g. because it is not well-formed XML or exceeds `LoadOptions.MaxXmlFileSize`, so `TaskDataSet.LinkList` is `null`. Reported when loading, on every save and by `TaskDataSet.ValidateAsync`. Saving back to where the set was loaded from keeps the file unchanged, saving elsewhere copies it unchanged, and saving a single XML file leaves it out, until `TaskDataSet.LinkList` is set: to a new link list, which replaces it, or to `null`, which removes it.

Message: `The link list '{0}' cannot be read ({1}); TaskDataSet.LinkList is empty, and the file is {2}`

Arguments:

- `{0}` the link list's path
- `{1}` why, as the system or the reader gives it
- `{2}` what happens to the file (`FileOutcome`)

### ISOX5031

**Point file not read**: Error, category Files, `IsoXmlDiagnostics.PointFileNotRead`

A binary point file cannot be read from storage, e.g. because it was removed or locked after loading, access to it is denied, it is larger than `LoadOptions.MaxSetSize` allows, or its zip entry is damaged or does not match its stated size or checksum. Reported by `TaskDataSet.ValidateAsync`, which then does not check the points of the file and continues; reading the points throws instead. A file the set does not contain or cannot use is reported as `IsoXmlDiagnostics.ReferencedFileMissing` or `IsoXmlDiagnostics.FileUnavailable`.

Message: `The point file '{0}' cannot be read ({1}); its points are not checked`

Arguments:

- `{0}` the file's path in the set
- `{1}` the reason, as the system gives it

### ISOX5032

**TimeLog header not read**: Error, category Files, `IsoXmlDiagnostics.TimeLogHeaderNotRead`

A TimeLog header cannot be read, or does not describe the records: it is not well-formed XML, nests elements more than 256 levels deep, has a root element other than TIM, or logs a position field whose size in a record is not known; or it cannot be read from storage, e.g. because it was removed or locked after loading, access to it is denied, it is larger than `LoadOptions.MaxSetSize` allows, or its zip entry is damaged or does not match its stated size or checksum. `TaskDataSet.OpenTimeLogAsync` throws for such a TimeLog. Reported by `TaskDataSet.ValidateAsync`, which reads the header of every binary TimeLog, and by `TaskDataSet.ReadTimeLogHeadersAsync`, which also reports it for a TimeLog of a type other than 1. A header the set does not contain or cannot use is reported as `IsoXmlDiagnostics.ReferencedFileMissing` or `IsoXmlDiagnostics.FileUnavailable`.

Message: `The TimeLog header '{0}' cannot be read ({1}); its TimeLog cannot be opened`

Arguments:

- `{0}` the file's path in the set
- `{1}` the reason

### ISOX5033

**File not named**: Warning, category Files, `IsoXmlDiagnostics.FileNotNamed`

The set has a file named as a grid's, a TimeLog's or a binary point file's (`GRDnnnnn.BIN`, `TLGnnnnn.BIN`, `TLGnnnnn.XML` or `PNTnnnnn.BIN`) that no element of the task data names, e.g. one left when its grid, TimeLog or point was removed, or by a grid renamed between two stores of its cells. A save keeps it with the set although nothing uses it, and an element later given its name would reference it. Remove it with `TaskDataSetFiles.Remove`, or name it again. Other files, such as those an attached file (`AFE`) would name, are not reported, and none is while an external file is missing or cannot be read, as its elements may name them. Reported only by `TaskDataSet.ValidateAsync`, not when loading or saving.

Message: `No element of the task data names the file '{0}'; a save keeps it with the set although nothing uses it`

Arguments:

- `{0}` the file's path in the set

### ISOX5034

**TimeLog header not followed**: Warning, category Files, `IsoXmlDiagnostics.TimeLogHeaderNotFollowed`

In a set of version 1 or 2, a TimeLog header gives values for the time and the position, which would then be the same for every record, but the first record shows that the records hold the time and every position field themselves. They are read from the records. The library does not support these versions and knows no schema of them; ADAPT's ISOv4Plugin reads such TimeLogs so too. Reported by `TaskDataSet.OpenTimeLogAsync` only, as it takes the binary file to tell.

Message: `The TimeLog header '{0}' gives fixed values for the position, but the first record holds its own; the records are read with every position field. Version {1} is not supported`

Arguments:

- `{0}` the header file
- `{1}` the major version of the set, as a number

## DDI data dictionary (ISOX6xxx)

| Code | Title | Severity |
|---|---|---|
| [ISOX6001](#isox6001) | DDI export field unreadable | Warning |
| [ISOX6002](#isox6002) | DDI export entry unreadable | Warning |
| [ISOX6003](#isox6003) | Duplicate DDI export entry | Warning |
| [ISOX6004](#isox6004) | DDI export field missing | Warning |

### ISOX6001

**DDI export field unreadable**: Warning, category DataDictionary, `IsoXmlDiagnostics.DdiExportFieldUnreadable`

A field of a DDI export entry cannot be read; it is left empty. Reported by `DdiDictionary.LoadIsobusNetExportAsync`.

Message: `DD Entity {0}: the value '{2}' of the field '{1}' cannot be read; it is left empty`

Arguments:

- `{0}` the DDI
- `{1}` the field as the export names it
- `{2}` the text

### ISOX6002

**DDI export entry unreadable**: Warning, category DataDictionary, `IsoXmlDiagnostics.DdiExportEntryUnreadable`

An entry of a DDI export has no readable DDI number; it is skipped. Reported by `DdiDictionary.LoadIsobusNetExportAsync`.

Message: `The entry '{0}' has no readable DDI number; it is skipped`

Arguments:

- `{0}` the entry's first line

### ISOX6003

**Duplicate DDI export entry**: Warning, category DataDictionary, `IsoXmlDiagnostics.DdiExportDuplicateEntry`

A DDI appears more than once in a DDI export; the first entry is used. Reported by `DdiDictionary.LoadIsobusNetExportAsync`.

Message: `DD Entity {0} appears more than once; the first entry is used`

Arguments:

- `{0}` the DDI

### ISOX6004

**DDI export field missing**: Warning, category DataDictionary, `IsoXmlDiagnostics.DdiExportFieldMissing`

A field name of a DDI export entry is not where the export puts it; the fields from the one before it on are left empty, since their text cannot be told apart. Reported by `DdiDictionary.LoadIsobusNetExportAsync`.

Message: `DD Entity {0}: the field '{1}' is missing; the fields from '{2}' on are left empty`

Arguments:

- `{0}` the DDI
- `{1}` the field missing
- `{2}` the first field left empty

## Conversion (ISOX7xxx)

| Code | Title | Severity |
|---|---|---|
| [ISOX7001](#isox7001) | Removed by conversion | Warning |
| [ISOX7002](#isox7002) | Value changed by conversion | Warning |
| [ISOX7003](#isox7003) | Value not defined in the target version | Error |
| [ISOX7004](#isox7004) | Cannot be converted | Error |
| [ISOX7005](#isox7005) | Point file written inline | Info |
| [ISOX7006](#isox7006) | Coordinates rounded | Info |
| [ISOX7007](#isox7007) | Source version not supported | Error |

### ISOX7001

**Removed by conversion**: Warning, category Conversion, `IsoXmlDiagnostics.RemovedByConversion`

Converting to another version removes an element, an attribute or a file that the target version does not define, e.g. a guidance group with its point files for version 3. Reported by `TaskDataSet.ConvertAsync` once per kind, at the first element, with their number; with `ConversionOptions.Strict` the conversion is refused instead.

Message: `{0} is not defined in ISOXML version {1} and is removed`

Arguments:

- `{0}` what is removed, as text (an element, attribute or file, with an ID, or a count when it is removed from several)
- `{1}` the target version

### ISOX7002

**Value changed by conversion**: Warning, category Conversion, `IsoXmlDiagnostics.ValueChangedByConversion`

Converting to another version changes a value that the target version defines only in part: the flags it does not define are cleared, e.g. the control source flag of device process data for version 3. Reported by `TaskDataSet.ConvertAsync` once per attribute and value, at the first element, with their number; with `ConversionOptions.Strict` the conversion is refused instead.

Message: `{0} is {1}, which ISOXML version {2} does not fully define; it becomes {3}`

Arguments:

- `{0}` the attribute (with the element's ID, or a count)
- `{1}` the value
- `{2}` the target version
- `{3}` the value it becomes

### ISOX7003

**Value not defined in the target version**: Error, category Conversion, `IsoXmlDiagnostics.ValueNotInTargetVersion`

A value that the target version does not define, e.g. the task status Template for version 3. The conversion does not choose another value: it is refused, and nothing changes. Set a value the target version defines, or remove the element, and convert again. Reported by `TaskDataSet.ConvertAsync`.

Message: `{0} is {1}, which ISOXML version {2} does not define; set a value it defines, then convert`

Arguments:

- `{0}` the attribute and the element's ID
- `{1}` the value
- `{2}` the target version

### ISOX7004

**Cannot be converted**: Error, category Conversion, `IsoXmlDiagnostics.CannotBeConverted`

Something that cannot be converted to the target version without an interpretation, e.g. an allocation stamp with two positions, a structure label longer than version 3 allows, a point file holding points of a type version 3 does not define, or an external file that cannot be read. The conversion is refused, and nothing changes. Reported by `TaskDataSet.ConvertAsync`.

Message: `{0} cannot be converted to ISOXML version {1}: {2}`

Arguments:

- `{0}` what cannot be converted, as text
- `{1}` the target version
- `{2}` why (`ConversionRefusal`)
- `{3} to {6}` the values it names, `null` where it names fewer

### ISOX7005

**Point file written inline**: Info, category Conversion, `IsoXmlDiagnostics.PointFileInlined`

Converting to version 3, which has no binary point files, writes the points of point files into the task data and removes the files. Reported by `TaskDataSet.ConvertAsync` once, at the first point file, with the number of points of all point files.

Message: `{0} are written into the task data, as ISOXML version 3 has no point files`

Arguments:

- `{0}` the points and files, as text

### ISOX7006

**Coordinates rounded**: Info, category Conversion, `IsoXmlDiagnostics.CoordinatesRounded`

Converting to version 4 rounds coordinates (of grids, points and positions) that were read with more than the 9 fraction digits version 4 allows; 10^-9 degrees is about 0.1 mm, so this is information, and `ConversionOptions.Strict` allows it. Reported by `TaskDataSet.ConvertAsync` once, at the task data file, with the number of coordinates in all files of the set.

Message: `{0} coordinates with more than 9 fraction digits are rounded to 9, as ISOXML version 4 allows`

Arguments:

- `{0}` the number of coordinates

### ISOX7007

**Source version not supported**: Error, category Conversion, `IsoXmlDiagnostics.SourceVersionNotSupported`

The set's version (`IsoTaskData.VersionMajor`) is neither 3 nor 4, e.g. a value loaded from a file that the standard does not define (`IsoXmlDiagnostics.UndefinedEnumValue`). The library knows the differences between versions 3 and 4 only, so it cannot tell what converting such a set changes; nothing changes. Reported by `TaskDataSet.ConvertAsync` at the root element.

Message: `The set is version {0} (ISO11783_TaskData.VersionMajor), not 3 or 4, so what converting it to version {1} changes is not known; nothing changed`

Arguments:

- `{0}` the set's version as read
- `{1}` the target version
