using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Grids;

/// <summary>
/// The cells of a grid (<c>GRD</c>): <see cref="ZoneGridCells"/> for grid type 1, <see cref="ValueGridCells"/> for grid
/// type 2. Read them with <see cref="TaskDataSet.ReadGridCellsAsync"/>, create them with
/// <see cref="TaskDataSet.CreateZoneGridCells"/> or <see cref="TaskDataSet.CreateValueGridCells"/>, and store changes in
/// the set with <see cref="TaskDataSet.SetGridCells"/>.
/// </summary>
/// <remarks>
/// <para>
/// Row 0 is the southernmost row and column 0 the westernmost column. In the grid file the cells follow one another
/// without a header, row by row from the south and, in each row, from the west; a cell of grid type 1 is one byte, the
/// code of a treatment zone of the task; a cell of grid type 2 holds a signed 32-bit little-endian value for each
/// process data variable directly in the grid's treatment zone (<see cref="IsoGrid.TreatmentZoneCode"/>), in order.
/// ISO 11783-10 (Annex D.27) states that the cells hold a reference to a treatment zone or a process data variable
/// value and form a complete array in ascending order; the layout in detail comes from implementations (ISOv4Plugin,
/// isoxml-go and the Java ISOXML parser of the SDSD project agree), except which variables a cell of type 2 holds: the
/// Java parser counts only those whose value is 0. Writing a type 2 grid whose template variables all have the value 0
/// gives a file that all three read alike.
/// </para>
/// <para>
/// A code that several zones of the task have names none of them: a cell of grid type 1 with it is kept like a cell
/// naming a missing zone, and a grid of type 2 whose template code it is cannot be read. Implementations differ here
/// (the Java parser takes the last zone, isoxml-go the last for grid type 1 and the first for grid type 2, ISOv4Plugin
/// the first for grid type 1 and refuses a duplicate template zone for grid type 2), and this library assumes none of
/// their rules.
/// </para>
/// </remarks>
public abstract class GridCells
{
    private protected GridCells(TaskDataSet set, IsoTask task, IsoGrid grid, GridLayout layout, byte[] data, IReadOnlyList<Diagnostic> diagnostics)
    {
        Set = set;
        Task = task;
        Grid = grid;
        Rows = layout.Rows;
        Columns = layout.Columns;
        CellSize = layout.CellSize;
        Data = data;
        Diagnostics = diagnostics;
        OwnFileName = grid.Parent is not null && grid.FileName.Length > 0 ? grid.FileName + ".BIN" : null;
    }

    /// <summary>The grid element.</summary>
    public IsoGrid Grid { get; }

    /// <summary>The task that holds the grid.</summary>
    public IsoTask Task { get; }

    /// <summary>The number of rows, from south to north.</summary>
    public int Rows { get; }

    /// <summary>The number of columns, from west to east.</summary>
    public int Columns { get; }

    /// <summary>
    /// The problems found when the cells were read: cells of grid type 1 that name a treatment zone the task does not
    /// have (ISOX2011), zone codes used by several zones (ISOX2012), and a file longer than its cells (ISOX5027).
    /// Empty for created cells. They are not updated when the task's zones change afterwards.
    /// </summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    internal TaskDataSet Set { get; }

    /// <summary>
    /// The grid's file when the cells were read or created, if the grid was then part of its task; the only existing
    /// file of the set that storing the cells may replace.
    /// </summary>
    internal string? OwnFileName { get; }

    private protected byte[] Data { get; }

    private protected int CellSize { get; }

    /// <summary>
    /// Returns the raw values of a cell, each with its process data variable: for grid type 1 the values of the
    /// variables directly in the cell's zone, for grid type 2 the cell's values for the template zone's variables.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    public abstract IReadOnlyList<GridValue> GetValues(int row, int column);

    /// <summary>
    /// Returns the area of a cell in degrees: from the grid's south-west corner, <paramref name="row"/> cell heights
    /// north and <paramref name="column"/> cell widths east, one cell in size.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    public GridCellBounds GetBounds(int row, int column)
    {
        _ = IndexOf(row, column);
        // Each edge is computed as the start of a row or column, so that neighbouring cells share it exactly.
        return new GridCellBounds(
            Start(Grid.MinimumNorthPosition, Grid.CellNorthSize, row),
            Start(Grid.MinimumEastPosition, Grid.CellEastSize, column),
            Start(Grid.MinimumNorthPosition, Grid.CellNorthSize, row + 1),
            Start(Grid.MinimumEastPosition, Grid.CellEastSize, column + 1));
    }

    /// <summary>
    /// Finds the cell a position lies in, e.g. to compare a logged position with the prescription for it. A cell holds
    /// its south and west edge, so a position on the edge between two cells lies in the cell north or east of it; the
    /// grid's own north and east edge belong to its last row and column. The cell found is the one whose
    /// <see cref="GetBounds"/> contain the position.
    /// </summary>
    /// <param name="position">The position; its altitude is ignored.</param>
    /// <param name="row">The cell's row, or 0 if the position is not in the grid.</param>
    /// <param name="column">The cell's column, or 0 if the position is not in the grid.</param>
    /// <returns>
    /// Whether the position lies in the grid; <see langword="false"/> also if the grid's cells have no size or no
    /// finite size.
    /// </returns>
    /// <remarks>
    /// The standard does not say which cell a position on an edge belongs to; this rule is what dividing by the cell
    /// size and rounding down gives.
    /// </remarks>
    public bool TryGetCell(GeoPosition position, out int row, out int column)
    {
        column = 0;
        if (!TryGetIndex(position.Latitude, Grid.MinimumNorthPosition, Grid.CellNorthSize, Rows, out row)
            || !TryGetIndex(position.Longitude, Grid.MinimumEastPosition, Grid.CellEastSize, Columns, out column))
        {
            row = 0;
            column = 0;
            return false;
        }

        return true;
    }

    /// <summary>
    /// The index of the cell, along one axis, whose start (as <see cref="GetBounds"/> computes it) is the last at or
    /// before <paramref name="value"/>, up to the end of the last cell.
    /// </summary>
    private static bool TryGetIndex(double value, double origin, double size, int count, out int index)
    {
        index = 0;
        if (!ValueFormat.IsFinite(size) || size <= 0 || count <= 0 || !ValueFormat.IsFinite(value) || !ValueFormat.IsFinite(origin)
            || value < origin)
        {
            return false;
        }

        // The quotient can be off by one either way from rounding; the starts decide, as GetBounds computes them.
        var quotient = Math.Floor((value - origin) / size);
        var candidate = quotient >= count ? count - 1 : (int)quotient;
        while (candidate > 0 && Start(origin, size, candidate) > value)
        {
            candidate--;
        }

        while (candidate + 1 < count && Start(origin, size, candidate + 1) <= value)
        {
            candidate++;
        }

        if (Start(origin, size, candidate) > value || (candidate == count - 1 && value > Start(origin, size, count)))
        {
            return false;
        }

        index = candidate;
        return true;
    }

    /// <summary>Where the row or column with an index starts, along one axis; the index after the last gives the grid's end.</summary>
    private static double Start(double origin, double size, int index) => origin + (index * size);

    /// <summary>A copy of the content of the grid file.</summary>
    internal byte[] ToFileContent() => (byte[])Data.Clone();

    /// <summary>The offset of a cell in <see cref="Data"/>.</summary>
    private protected int IndexOf(int row, int column)
    {
        if (row < 0 || row >= Rows)
        {
            throw new ArgumentOutOfRangeException(nameof(row), row, $"The grid has {Rows} rows.");
        }

        if (column < 0 || column >= Columns)
        {
            throw new ArgumentOutOfRangeException(nameof(column), column, $"The grid has {Columns} columns.");
        }

        return ((row * Columns) + column) * CellSize;
    }
}

/// <summary>
/// The cells of a grid of type 1: each cell holds the code of a treatment zone of the task, whose process data
/// variables are the values to apply there.
/// </summary>
/// <remarks>
/// The zones are looked up in the task each time, so zones added or removed, or codes changed, after the cells were read
/// take effect at once.
/// </remarks>
public sealed class ZoneGridCells : GridCells
{
    internal ZoneGridCells(TaskDataSet set, IsoTask task, IsoGrid grid, GridLayout layout, byte[] data, IReadOnlyList<Diagnostic> diagnostics)
        : base(set, task, grid, layout, data, diagnostics)
    {
    }

    /// <summary>
    /// Returns the treatment zone of a cell: the zone whose code the cell holds, or <see langword="null"/> if the task
    /// has no zone or several zones with the code.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    public IsoTreatmentZone? GetZone(int row, int column) => ZoneOf(Task, Data[IndexOf(row, column)]);

    /// <summary>Returns the treatment zone code a cell holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    public byte GetZoneCode(int row, int column) => Data[IndexOf(row, column)];

    /// <inheritdoc/>
    /// <remarks>None if the task has no zone, or several zones, with the cell's code.</remarks>
    public override IReadOnlyList<GridValue> GetValues(int row, int column)
    {
        if (GetZone(row, column) is not { } zone)
        {
            return Array.Empty<GridValue>();
        }

        var values = new GridValue[zone.ProcessDataVariables.Count];
        for (var i = 0; i < values.Length; i++)
        {
            var variable = zone.ProcessDataVariables[i];
            values[i] = new GridValue(variable, variable.Value);
        }

        return values;
    }

    /// <summary>Sets the treatment zone of a cell.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <param name="code">The code of a treatment zone of the task.</param>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    /// <exception cref="ArgumentException">The task has no treatment zone, or several zones, with the code.</exception>
    public void SetZone(int row, int column, byte code)
    {
        var index = IndexOf(row, column);
        if (ZoneOf(Task, code) is null)
        {
            throw new ArgumentException($"{ElementLocation.Describe(Task)} has no single treatment zone with the code {code}.", nameof(code));
        }

        Data[index] = code;
    }

    /// <summary>The distinct codes the cells hold.</summary>
    internal IEnumerable<byte> UsedCodes()
    {
        var seen = new bool[256];
        foreach (var code in Data)
        {
            if (!seen[code])
            {
                seen[code] = true;
                yield return code;
            }
        }
    }

    /// <summary>The only zone of the task with the code, or <see langword="null"/> if it has none or several.</summary>
    internal static IsoTreatmentZone? ZoneOf(IsoTask task, byte code)
    {
        IsoTreatmentZone? found = null;
        foreach (var zone in task.TreatmentZones)
        {
            if (zone.HasCode && zone.Code == code)
            {
                if (found is not null)
                {
                    return null;
                }

                found = zone;
            }
        }

        return found;
    }
}

/// <summary>
/// The cells of a grid of type 2: each cell holds a raw value for each process data variable directly in the grid's
/// treatment zone, the template zone.
/// </summary>
/// <remarks>
/// The template zone and its variables are fixed when the cells are read or created, since they decide the size of a
/// cell; <see cref="TaskDataSet.SetGridCells"/> refuses the cells if they changed since.
/// </remarks>
public sealed class ValueGridCells : GridCells
{
    private const int ValueSize = 4;

    private readonly IsoProcessDataVariable[] _variables;

    internal ValueGridCells(TaskDataSet set, IsoTask task, IsoGrid grid, GridLayout layout, byte[] data, IReadOnlyList<Diagnostic> diagnostics)
        : base(set, task, grid, layout, data, diagnostics)
    {
        TemplateZone = layout.TemplateZone!;
        _variables = layout.Variables;
        Variables = Array.AsReadOnly(_variables);
    }

    /// <summary>
    /// The treatment zone named by <see cref="IsoGrid.TreatmentZoneCode"/>: its process data variables say what the
    /// values of a cell are.
    /// </summary>
    public IsoTreatmentZone TemplateZone { get; }

    /// <summary>The variables a cell holds a value for: those directly in <see cref="TemplateZone"/>, in order.</summary>
    public IReadOnlyList<IsoProcessDataVariable> Variables { get; }

    /// <summary>Returns the raw value a cell holds for the variable at <paramref name="index"/> of <see cref="Variables"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid, or the index outside <see cref="Variables"/>.</exception>
    public int GetValue(int row, int column, int index)
    {
        var cell = IndexOf(row, column);
        if (index < 0 || index >= _variables.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"A cell holds {_variables.Length} values.");
        }

        return BinaryPrimitives.ReadInt32LittleEndian(Data.AsSpan(cell + (index * ValueSize), ValueSize));
    }

    /// <inheritdoc/>
    public override IReadOnlyList<GridValue> GetValues(int row, int column)
    {
        var cell = IndexOf(row, column);
        var values = new GridValue[_variables.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = new GridValue(_variables[i], BinaryPrimitives.ReadInt32LittleEndian(Data.AsSpan(cell + (i * ValueSize), ValueSize)));
        }

        return values;
    }

    /// <summary>Sets the raw values of a cell, one for each of <see cref="Variables"/>, in order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    /// <exception cref="ArgumentException">The number of values is not the number of <see cref="Variables"/>.</exception>
    public void SetValues(int row, int column, params int[] values)
    {
        Guard.NotNull(values);
        var cell = IndexOf(row, column);
        if (values.Length != _variables.Length)
        {
            throw new ArgumentException(
                $"A cell holds {_variables.Length} values, one for each variable of the template zone; {values.Length} were given.", nameof(values));
        }

        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(Data.AsSpan(cell + (i * ValueSize), ValueSize), values[i]);
        }
    }
}

/// <summary>A raw value of a grid cell, with the process data variable that says what it is.</summary>
/// <param name="Variable">The variable: its DDI, product and value presentation.</param>
/// <param name="Value">The raw value.</param>
public readonly record struct GridValue(IsoProcessDataVariable Variable, int Value);

/// <summary>The area of a grid cell, in degrees (WGS84, as the grid states its position).</summary>
/// <param name="South">The southern edge (latitude).</param>
/// <param name="West">The western edge (longitude).</param>
/// <param name="North">The northern edge (latitude).</param>
/// <param name="East">The eastern edge (longitude).</param>
public readonly record struct GridCellBounds(double South, double West, double North, double East);

/// <summary>What the cells of a grid hold and how large they are, taken from the grid and its task.</summary>
internal sealed record GridLayout(
    IsoGridType Type,
    int Rows,
    int Columns,
    int CellSize,
    IsoTreatmentZone? TemplateZone,
    IsoProcessDataVariable[] Variables,
    Dictionary<byte, IsoTreatmentZone> Zones,
    HashSet<byte> DuplicatedCodes);
