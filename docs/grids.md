# Grids

A grid (`GRD`) is a raster of cells over a field, for example a prescription map of application rates. The grid
element (`IsoGrid`) belongs to a task and describes the layout; the cells are stored in a binary file `GRDnnnnn.BIN`
of the set. A task has at most one grid. The cell types are in the `AgriSharp.IsoXml.Grids` namespace; the
element classes are in `AgriSharp.IsoXml.Model`.

## Grid types

| Type | `IsoGridType` | A cell holds | Cells class |
|---|---|---|---|
| 1 | `Type1` | The code of a treatment zone of the task, whose process data variables are the values to apply there | `ZoneGridCells` |
| 2 | `Type2` | A value for each process data variable of one treatment zone, the template zone (`IsoGrid.TreatmentZoneCode`) | `ValueGridCells` |

The layout of an `IsoGrid`:

- `MinimumNorthPosition` and `MinimumEastPosition`: the south-west corner, in degrees (WGS84).
- `CellNorthSize` and `CellEastSize`: the size of a cell, in degrees; for metres see
  [Metres and degrees](geometry.md#metres-and-degrees).
- `MaximumRow` and `MaximumColumn`: the number of rows and columns (a count, not the last index).
- `FileName`: the binary file without extension, e.g. `GRD00001`.

Row 0 is the southernmost row and column 0 the westernmost column.

### Where a grid lies

The layout gives the area a grid covers without reading its cells, e.g. to place a map before the cells are read:

```csharp
var south = grid.MinimumNorthPosition;
var west = grid.MinimumEastPosition;
var north = south + (grid.MaximumRow * grid.CellNorthSize);
var east = west + (grid.MaximumColumn * grid.CellEastSize);
var usable = north > south && east > west;   // false if the cells have no size or the grid no rows or columns
```

A layout value the grid lacks reads as 0 and is in the load diagnostics (ISOX1005); a missing corner still gives an
area, at latitude or longitude 0.

Once read, `GetBounds` gives the same corners: those of the first and the last cell.

```csharp
var (south, west, _, _) = cells.GetBounds(0, 0);
var (_, _, north, east) = cells.GetBounds(cells.Rows - 1, cells.Columns - 1);
```

`TryGetCell` finds the cell a position lies in, e.g. to compare a logged position with what the prescription
planned for it:

```csharp
if (cells is ZoneGridCells zones && zones.TryGetCell(new GeoPosition(47.5, 8.5), out var row, out var column))
{
    var zone = zones.GetZone(row, column);
}
```

A cell holds its south and west edge, so a position on the edge between two cells lies in the cell north or east of
it; the grid's own north and east edge belong to its last row and column. Outside the grid, `TryGetCell` returns
`false`. The standard does not say which cell a position on an edge belongs to; this rule is what dividing by the cell
size and rounding down gives.

## Reading cells

`ReadGridCellsAsync` reads the whole file into memory and returns `ZoneGridCells` for type 1 or `ValueGridCells` for
type 2. Both derive from `GridCells`.

```csharp
var grid = set.TaskData.Tasks[0].Grids[0];
var cells = await set.ReadGridCellsAsync(grid);

for (var row = 0; row < cells.Rows; row++)
{
    for (var column = 0; column < cells.Columns; column++)
    {
        GeoBounds bounds = cells.GetBounds(row, column);   // South, West, North, East in degrees
        foreach (GridValue value in cells.GetValues(row, column))
        {
            Console.WriteLine($"{bounds.South} {bounds.West}: DDI {value.Variable.Ddi} = {value.Value}");
        }
    }
}
```

`GetValues` returns the raw values of a cell, each with its process data variable: for type 1 the variables of the
cell's zone, for type 2 the template zone's variables. Each type has its own members as well:

- `ZoneGridCells`: `GetZoneCode(row, column)` and `GetZone(row, column)`. The zones are looked up in the task each
  time, so later changes to the task's zones take effect at once. `GetZone` returns `null` if the task has no zone,
  or several zones, with the code.
- `ValueGridCells`: `TemplateZone`, `Variables`, and `GetValue(row, column, index)` for the variable at `index`.

`cells.Diagnostics` lists problems found while reading: cells that name a zone the task does not have (ISOX2011),
zone codes used by several zones (ISOX2012), and a file longer than its cells (ISOX5027). Such cells are kept. A
code that several zones of a task have names none of them; implementations differ here, and the library assumes
none of their rules.

`ReadGridCellsAsync` throws `IsoXmlFormatException` if the grid has no file name, if it lacks its position, cell
size, rows or columns, if its type is not 1 or 2, if a type 2 grid's template zone is missing, duplicated or has no
variables, or if the file is missing, unreadable or too short. It throws `IsoXmlLimitExceededException` if the file is
larger than .NET can hold in memory or than `LoadOptions.MaxSetSize`, and `ArgumentException` only for a grid that is
not part of a task of the set.

To refuse a grid that is too large for the app before reading it, check the size of its file:

```csharp
var file = set.Files.Find(grid.FileName + ".BIN");
if (file?.Length > 50_000_000)
{
    // Too large to show; the length is null if the source does not tell it before reading.
}
```

### Showing a value

Values are raw. `IsoValuePresentation.GetDisplayValue` computes (raw + `Offset`) × `Scale` for the variable's value
presentation. ISO 11783-10 states this formula for the device value presentation; for the task data's value
presentation (`VPN`) the library follows an implementation. The value is not rounded; to show it with the
presentation's decimals and unit:

```csharp
var presentation = value.Variable.ValuePresentation?.Target;
string text = presentation?.GetDisplayValue(value.Value) is double shown
    ? Math.Round(shown, presentation.NumberOfDecimals).ToString("F" + presentation.NumberOfDecimals, CultureInfo.InvariantCulture)
        + (string.IsNullOrWhiteSpace(presentation.UnitDesignator) ? "" : " " + presentation.UnitDesignator)
    : value.Value.ToString(CultureInfo.InvariantCulture);   // no presentation, or an unusable one: the raw value
```

Round with `Math.Round` before formatting: the `F` format alone rounds some values differently on .NET Framework
and .NET (0.125 with two decimals is 0.13 on .NET Framework and 0.12 on .NET). `Math.Round` rounds halves to the
even digit; pass a `MidpointRounding` to round them otherwise. The culture and the place of the unit are the app's
choice. A file may state more decimals than the schema's 7, which loading reports but keeps; `Math.Round` throws for
more than 15.

Like any required attribute of an element built in code, a value presentation's offset and scale count as missing
until they are set, although `Offset` reads 0. `GetDisplayValue` returns `null` until then, and saving reports each
required attribute that is missing (ISOX1005), the number of decimals too. Set the offset to 0 for none.

For DDI 1, a setpoint volume per area application rate in mm³/m² with a resolution of 0.01 (ISO 11783-11 data
dictionary), one raw unit is 0.0001 l/ha:

```csharp
var presentation = new IsoValuePresentation
{
    Id = new IsoId("VPN", 1), Offset = 0, Scale = 0.0001, NumberOfDecimals = 0, UnitDesignator = "l/ha",
};
```

The same holds for a device's value presentation (`IsoDeviceValuePresentation`, see [TimeLogs](timelogs.md)). Both
implement `IIsoValuePresentation`, so code that shows a value, such as the example above, can take either. The data
dictionary does not: `DdiEntry.GetScaledValue` gives a value in the dictionary's unit, with a resolution but no number
of decimals (see [DDI data dictionary](ddi-dictionary.md)).

### Entering a value

`GetRawValue` goes the other way: from a value as presented, such as a rate a user typed or one computed for a cell, to
the raw value a variable or cell holds. It divides by `Scale`, subtracts `Offset` and rounds to the nearest whole
number, an exact half of the raw value away from zero (with no offset, a quotient of 150.5 gives 151). The value and the
scale count as written, to 15 significant digits, so 1.005 with a scale of 0.01 is the half 100.5 and gives 101. ISO
11783-10 states only the presenting direction, for the device's value presentation; this direction and its rounding are
the library's. It returns `null` if the presentation has no usable offset or scale, or the raw value does not fit the 32
bits that process data values and the values in type 2 grid cells have:

```csharp
if (presentation.GetRawValue(rate) is int raw)
{
    cells.SetValues(row, column, raw);   // one raw value per variable of the template zone
}
```

A value between two raw values is rounded. To accept only values that can be stored as they are, for example in a
field where a user types a rate, compare the presented result with the value, both with 15 significant digits, so that
1.23 with a scale of 0.01 counts as exact although 123 × 0.01 is not exactly 1.23 as a double:

```csharp
bool exact = presentation.GetRawValue(value) is int raw
    && presentation.GetDisplayValue(raw)!.Value.ToString("G15", CultureInfo.InvariantCulture)
        == value.ToString("G15", CultureInfo.InvariantCulture);
```

A value presentation may also name a colour legend (`ColourLegend`): colours for ranges of values. The schema does not
say whether the ranges hold raw or shown values. Its colours, like those of treatment zones, polygons, line strings
and points, are numbers from 0 to 254. The schema states no meaning. isoxml-go has helpers that treat them as colour
indexes of the virtual terminal (ISO 11783-6); published colour tables differ for codes 232 and above. The library
does not map them to colours.

## Creating grids

Create empty cells for a task, fill them, and store them with `SetGridCells`. Nothing changes in the set until then.
`SetGridCells` sets the file content and the grid's stated file length. A grid that is not yet part of the task is
added to it, with the next free file name `GRDnnnnn` if it has none. The change reaches storage with the next save.

Set the grid's type before creating its cells: `CreateZoneGridCells` takes a type 1 grid and `CreateValueGridCells` a
type 2 grid, and both throw `ArgumentException` for another type or none. The cells are a binary file, so save a set
with grids as a folder or zip file: a single XML file leaves them out (ISOX5010).

### Laying out a grid

`SetLayout` sets the six layout attributes from a box to cover, a `GeoBounds` of south, west, north and east in
degrees. A field's box comes from its region (`GeoRegion.GetBounds`, the box of its outer rings), or the app gives its
own, e.g. from a shape drawn by the user. There are two ways to fill the box:

```csharp
var bounds = (await set.ReadRegionAsync(partfield)).GetBounds()
    ?? throw new InvalidOperationException("The field has no boundary.");

grid.SetLayout(bounds, 10);      // cells of 10 m × 10 m, as many as it takes to cover the box
grid.SetLayout(bounds, 40, 60);  // 40 rows and 60 columns of equal size, ending at the box
```

With a cell size in metres, the cells have that size at the box's middle latitude (see [Metres and
degrees](geometry.md#metres-and-degrees)). The grid starts at the box's south-west corner and reaches past its northern
and eastern edge by less than a cell, so that the cells have the size asked for, e.g. to match a machine's working
width. With rows and columns, the box is divided evenly: the grid ends at the box, to the last digits, and the cells
have the size that gives. Either way the corner is rounded down to the 9 decimals the grid is saved with, so that the
saved grid still covers the box. The standard does not say how to lay out a grid; both layouts are the library's.

A grid is a rectangle, so cells lie outside the field wherever its outline does not fill the box; the app decides what
they hold, e.g. a rate of 0. `SetLayout` changes only the layout: set it before creating the cells. It throws
`ArgumentException` for a box that is not one on the earth or, divided into rows and columns, has no height or width,
and `ArgumentOutOfRangeException` for a cell larger than the grid's 1 degree, or more rows or columns than a grid can
have. A box across the 180th meridian is not supported: that of such a field spans the other way round the earth (see
[Metres and degrees](geometry.md#metres-and-degrees)), and `SetLayout` refuses any box wider than 180 degrees of
longitude with an `ArgumentException`.

### Type 2: a value per cell

The template zone must be in place before creating the cells: its process data variables say what a cell holds.

```csharp
var template = new IsoTreatmentZone { Code = 1 };
template.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(0x0001), Value = 0 });
task.TreatmentZones.Add(template);

var grid = new IsoGrid
{
    MinimumNorthPosition = 47.5, MinimumEastPosition = 8.5,
    CellNorthSize = 0.0001, CellEastSize = 0.0002,
    MaximumRow = 2, MaximumColumn = 3,
    Type = IsoGridType.Type2,
    TreatmentZoneCode = 1,
};

var cells = set.CreateValueGridCells(task, grid);
cells.SetValues(0, 0, 1_500_000);   // one value for each of cells.Variables, in order: 150 l/ha for DDI 1
set.SetGridCells(cells);
```

Every cell starts with the value 0 for every variable. Implementations differ in which template variables a type 2
cell holds when some of them have a value other than 0; a grid whose template variables all have the value 0 is read
alike.

### Type 1: a zone per cell

```csharp
var low = new IsoTreatmentZone { Code = 1, Designator = "Low" };
low.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(0x0001), Value = 1_000_000 });   // 100 l/ha
var high = new IsoTreatmentZone { Code = 2, Designator = "High" };
high.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(0x0001), Value = 2_000_000 });   // 200 l/ha
task.TreatmentZones.Add(low);
task.TreatmentZones.Add(high);

var cells = set.CreateZoneGridCells(task, new IsoGrid
{
    MinimumNorthPosition = 47.5, MinimumEastPosition = 8.5,
    CellNorthSize = 0.0001, CellEastSize = 0.0002,
    MaximumRow = 2, MaximumColumn = 2,
    Type = IsoGridType.Type1,
});
for (var row = 0; row < cells.Rows; row++)
{
    for (var column = 0; column < cells.Columns; column++)
    {
        cells.SetZone(row, column, column == 0 ? (byte)1 : (byte)2);
    }
}

set.SetGridCells(cells);
```

Every cell starts with zone code 0. If the task has no zone 0, `SetGridCells` refuses the cells until every cell is
set. `SetZone` throws `ArgumentException` for a code that no zone, or several zones, of the task have.

### Changing a grid

Cells read with `ReadGridCellsAsync` can be changed and stored with `SetGridCells` too. To replace the cells of the
task's grid, pass that grid to `CreateZoneGridCells` or `CreateValueGridCells`. `SetGridCells` refuses cells if the grid's
type, rows, columns or treatment zone code, or the template zone's variables, changed since they were read or created.

Cells can be stored again after a change, also new ones: `SetGridCells` replaces the grid's file each time, while the
grid keeps its file name (a renamed grid leaves its old file in the set).

Removing a grid from its task, or the task from the set, leaves its file in the set, and saving writes it. The grid
keeps that file as its own: storing cells of the same grid again adds it back and replaces the file, but another grid
of that file name is refused until the file is removed. Remove the file too:

```csharp
task.Grids.Remove(grid);
set.Files.Remove(grid.FileName + ".BIN");
```

`ValidateAsync` warns about a file named as a grid's, a TimeLog's or a point file's that no element names (ISOX5033).

## Validation

`ValidateAsync` checks each grid against the length of its file, without reading its cells: a file size that does not
match the layout (ISOX3001), an unusable treatment zone (ISOX3002, with a `GridZoneProblem` argument), treatment zones
of the task that share a code (ISOX2012), a task with more than one grid (ISOX3006) and a grid file that another element
names too (ISOX3007); the standard allows neither (ISO 11783-10, Annex D.27). A grid that passes can still be too large
to read into memory.

See [ReadGrid.cs](../samples/AgriSharp.IsoXml.Samples/ReadGrid.cs) for a runnable prescription map, and
[BuildPrescription.cs](../samples/AgriSharp.IsoXml.Samples/BuildPrescription.cs) for one built for a field from start
to end: free IDs, a value presentation, a grid of 10 m cells over the field's boundary and rates entered as presented.
