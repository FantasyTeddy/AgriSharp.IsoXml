using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Grids;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    private const int MaxArraySize = 0x7FFFFFC7; // the largest byte array .NET allows

    /// <summary>
    /// Reads the cells of a grid of the set from its binary file: <see cref="ZoneGridCells"/> for grid type 1,
    /// <see cref="ValueGridCells"/> for grid type 2; e.g.
    /// <c>var cells = await set.ReadGridCellsAsync(task.Grids[0]); cells.GetValues(0, 0);</c>.
    /// </summary>
    /// <remarks>
    /// The whole file is read into memory. A cell of grid type 1 that names a treatment zone the task does not have, or
    /// a code that several zones of the task have, is kept; both are reported in <see cref="GridCells.Diagnostics"/>. A
    /// file longer than its cells need gives its cells, and the bytes after them are reported and left out (storing the
    /// cells writes the file without them).
    /// </remarks>
    /// <param name="grid">A grid of a task of the set.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cells; they can be changed and stored with <see cref="SetGridCells"/>.</returns>
    /// <exception cref="ArgumentException">The grid is not part of a task of the set, or has no file name.</exception>
    /// <exception cref="IsoXmlFormatException">
    /// The grid lacks its position, cell size, rows or columns; the grid type is not 1 or 2; for grid type 2 the task has
    /// no zone or several zones with the grid's treatment zone code, or that zone has no process data variables; the set
    /// lacks the file or it cannot be read; or the file is shorter than the number of rows × columns × the size of a
    /// cell.
    /// </exception>
    /// <exception cref="IsoXmlLimitExceededException">The file would be larger than .NET can hold in memory, or than <see cref="LoadOptions.MaxSetSize"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read, as access to it is denied.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    public async Task<GridCells> ReadGridCellsAsync(IsoGrid grid, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(grid);
        var task = TaskOfGrid(grid, nameof(grid));
        if (grid.FileName.Length == 0)
        {
            throw new ArgumentException("The grid has no file name.", nameof(grid));
        }

        var diagnostics = new List<Diagnostic>();
        var layout = LayoutOf(grid, task, diagnostics, message => new IsoXmlFormatException(message, ElementLocation.For(grid)));
        var expected = ExpectedFileSize(layout, grid);
        var name = grid.FileName + ".BIN";
        var file = FindReferencedFile(name)
            ?? throw new IsoXmlFormatException($"The set does not contain the grid file '{name}'.", new DiagnosticLocation(name));
        if (!file.IsAvailable)
        {
            throw new IsoXmlFormatException($"The grid file '{file.RelativePath}' cannot be read: {file.UnavailableReason}", new DiagnosticLocation(file.RelativePath));
        }

        if (file.Length is { } known && known < expected)
        {
            throw WrongSize(file.RelativePath, known, layout, expected);
        }

        ArraySegment<byte> content;
        var stream = await OpenContentAsync(file, session: null, budget: null, cancellationToken).ConfigureAwait(false);
        try
        {
            content = await ReadIntoMemoryAsync(file.RelativePath, stream, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }

        if (content.Count < expected)
        {
            throw WrongSize(file.RelativePath, content.Count, layout, expected);
        }

        if (content.Count > expected)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.GridFileTooLong,
                new DiagnosticLocation(file.RelativePath),
                file.RelativePath,
                content.Count,
                layout.Rows,
                layout.Columns,
                layout.CellSize,
                expected,
                content.Count - expected));
            content = new ArraySegment<byte>(content.Array!, content.Offset, expected);
        }

        // ReadIntoMemoryAsync returns a buffer of its own, never the set's stored content, so the cells may keep it.
        var data = content.Offset == 0 && content.Count == content.Array!.Length ? content.Array : content.ToArray();
        if (layout.Type == IsoGridType.Type1)
        {
            ReportUnknownZones(grid, task, layout, data, diagnostics);
            return new ZoneGridCells(this, task, grid, layout, data, diagnostics.AsReadOnly());
        }

        return new ValueGridCells(this, task, grid, layout, data, diagnostics.AsReadOnly());
    }

    /// <summary>
    /// Creates empty cells for a grid of type 1 of a task, to fill and store with <see cref="SetGridCells"/>; e.g.
    /// <c>var cells = set.CreateZoneGridCells(task, new IsoGrid { Type = IsoGridType.Type1, … }); cells.SetZone(0, 0, 1);
    /// set.SetGridCells(cells);</c>. Nothing changes in the set until <see cref="SetGridCells"/>.
    /// </summary>
    /// <remarks>
    /// Every cell starts with zone code 0; if the task has no zone 0, <see cref="SetGridCells"/> refuses the cells until
    /// every cell is set. The grid's position, cell size, numbers of rows and columns, and type 1, must be set; its file
    /// name may be left empty to get the next free one.
    /// </remarks>
    /// <param name="task">A task of the set.</param>
    /// <param name="grid">A new grid, not part of any task, or the grid the task already has, to replace its cells.</param>
    /// <returns>The cells.</returns>
    /// <exception cref="ArgumentException">
    /// The task is not part of the set; the grid is part of another task; its position, cell size, rows or columns are
    /// missing; or its type is not 1.
    /// </exception>
    /// <exception cref="InvalidOperationException">The task already has another grid; a task can have at most one (ISO 11783-10, Annex D.27).</exception>
    /// <exception cref="IsoXmlLimitExceededException">The grid file would be larger than .NET can hold in memory.</exception>
    public ZoneGridCells CreateZoneGridCells(IsoTask task, IsoGrid grid)
    {
        var (layout, data) = CreateCells(task, grid, IsoGridType.Type1);
        return new ZoneGridCells(this, task, grid, layout, data, Array.Empty<Diagnostic>());
    }

    /// <summary>
    /// Creates empty cells for a grid of type 2 of a task, to fill and store with <see cref="SetGridCells"/>; e.g. for a
    /// new prescription <c>var cells = set.CreateValueGridCells(task, new IsoGrid { Type = IsoGridType.Type2,
    /// TreatmentZoneCode = 1, … }); cells.SetValues(0, 0, 250); set.SetGridCells(cells);</c>. Nothing changes in the set
    /// until <see cref="SetGridCells"/>.
    /// </summary>
    /// <remarks>
    /// Every cell starts with the value 0 for every variable. The grid's position, cell size, numbers of rows and
    /// columns, type 2 and treatment zone code must be set; its file name may be left empty to get the next free one.
    /// The task's zone with the grid's code, the template zone, must be in place: its process data variables say what a
    /// cell holds.
    /// </remarks>
    /// <param name="task">A task of the set.</param>
    /// <param name="grid">A new grid, not part of any task, or the grid the task already has, to replace its cells.</param>
    /// <returns>The cells.</returns>
    /// <exception cref="ArgumentException">
    /// The task is not part of the set; the grid is part of another task; its position, cell size, rows or columns are
    /// missing; its type is not 2; or the task has no zone or several zones with the grid's treatment zone code, or that
    /// zone has no process data variables.
    /// </exception>
    /// <exception cref="InvalidOperationException">The task already has another grid; a task can have at most one (ISO 11783-10, Annex D.27).</exception>
    /// <exception cref="IsoXmlLimitExceededException">The grid file would be larger than .NET can hold in memory.</exception>
    public ValueGridCells CreateValueGridCells(IsoTask task, IsoGrid grid)
    {
        var (layout, data) = CreateCells(task, grid, IsoGridType.Type2);
        return new ValueGridCells(this, task, grid, layout, data, Array.Empty<Diagnostic>());
    }

    /// <summary>
    /// Stores cells in the set: the grid's binary file gets their content and its stated length. A grid that is not yet
    /// part of its task is added to it, with the next free file name (<c>GRDnnnnn</c>) if it has none. Like every change
    /// to the set, it reaches storage with the next save.
    /// </summary>
    /// <param name="cells">Cells read or created for this set.</param>
    /// <exception cref="ArgumentException">The cells belong to another set.</exception>
    /// <exception cref="InvalidOperationException">
    /// The task is no longer part of the set; the grid is now part of another task, or the task has another grid; the
    /// grid's type, rows, columns or treatment zone code changed since the cells were read or created; for grid type 1 a
    /// cell names a code that no zone or several zones of the task have; for grid type 2 the template zone's variables
    /// changed, or another zone of the task now has its code; or the grid's file name cannot be a file of the set, is
    /// used by another element, or is the name of a file of the set other than the grid's own when the cells were read
    /// or created; or the grid has no file name and every name from GRD00001 to GRD99999 is taken.
    /// </exception>
    public void SetGridCells(GridCells cells)
    {
        Guard.NotNull(cells);
        if (!ReferenceEquals(cells.Set, this))
        {
            throw new ArgumentException("The cells belong to another set.", nameof(cells));
        }

        var task = cells.Task;
        var grid = cells.Grid;
        if (!ReferenceEquals(task.Parent, TaskData))
        {
            throw new InvalidOperationException("The task is no longer part of the set.");
        }

        try
        {
            CheckGridOfTask(task, grid, nameof(cells));
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }

        CheckUnchanged(cells);
        var name = grid.FileName.Length == 0 ? FreeGridName() : grid.FileName;
        CheckGridFileName(cells, name + ".BIN");
        var content = cells.ToFileContent();
        SetFileContent(name + ".BIN", f => f.Replace(new ArraySegment<byte>(content)));
        grid.FileName = name;
        grid.FileLength = checked((uint)content.Length);
        if (grid.Parent is null)
        {
            task.Grids.Add(grid);
        }
    }

    /// <summary>The layout and empty content of new cells of a grid of the given type.</summary>
    private (GridLayout Layout, byte[] Data) CreateCells(IsoTask task, IsoGrid grid, IsoGridType type)
    {
        Guard.NotNull(task);
        Guard.NotNull(grid);
        CheckTaskOfSet(task, nameof(task));
        CheckGridOfTask(task, grid, nameof(grid));
        if (!grid.HasType || grid.Type != type)
        {
            throw new ArgumentException($"The grid must be of type {(byte)type}.", nameof(grid));
        }

        var layout = LayoutOf(grid, task, diagnostics: null, message => new ArgumentException(message, nameof(grid)));
        return (layout, new byte[ExpectedFileSize(layout, grid)]);
    }

    private static IsoXmlFormatException WrongSize(string path, long size, GridLayout layout, int expected) =>
        new(
            string.Format(
                CultureInfo.InvariantCulture,
                "The grid file '{0}' has {1} bytes; {2} rows × {3} columns of {4} bytes need {5}.",
                path,
                size,
                layout.Rows,
                layout.Columns,
                layout.CellSize,
                expected),
            new DiagnosticLocation(path));

    /// <summary>Checks that a grid's file can be written without touching a file that belongs to something else.</summary>
    private void CheckGridFileName(GridCells cells, string fileName)
    {
        var grid = cells.Grid;
        if (FileNameProblem(fileName) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        foreach (var reference in FileReferencesOf(TaskData))
        {
            if (!ReferenceEquals(reference.Element, grid) && string.Equals(reference.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"The file '{fileName}' belongs to {ElementLocation.Describe(reference.Element)}.");
            }
        }

        if (FindFile(fileName) is not null && !string.Equals(fileName, cells.OwnFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The set already has a file '{fileName}' that is not the grid's own.");
        }
    }

    /// <summary>The task of the set that holds a grid.</summary>
    private IsoTask TaskOfGrid(IsoGrid grid, string paramName) =>
        grid.Parent is IsoTask task && ReferenceEquals(task.Parent, TaskData)
            ? task
            : throw new ArgumentException("The grid is not part of a task of the set's task data.", paramName);

    /// <summary>Checks that a grid is new or the task's own, and that the task has no other grid.</summary>
    private static void CheckGridOfTask(IsoTask task, IsoGrid grid, string paramName)
    {
        if (grid.Parent is not null && !ReferenceEquals(grid.Parent, task))
        {
            throw new ArgumentException("The grid is part of another element; it must be new or the task's own grid.", paramName);
        }

        if (task.Grids.Any(g => !ReferenceEquals(g, grid)))
        {
            throw new InvalidOperationException(
                $"{ElementLocation.Describe(task)} already has a grid; a task can have at most one (ISO 11783-10, Annex D.27).");
        }
    }

    /// <summary>
    /// What a grid's cells hold: for type 1 the task's zones by code (a code that several zones have names none of
    /// them), for type 2 the variables directly in the only zone with the grid's code.
    /// </summary>
    private static GridLayout LayoutOf(IsoGrid grid, IsoTask task, List<Diagnostic>? diagnostics, Func<string, Exception> fail)
    {
        if (!grid.HasType || grid.Type is not (IsoGridType.Type1 or IsoGridType.Type2))
        {
            throw fail($"The grid type of {ElementLocation.Describe(grid)} is not 1 or 2.");
        }

        if (!grid.HasMinimumNorthPosition || !grid.HasMinimumEastPosition || !grid.HasCellNorthSize || !grid.HasCellEastSize
            || !grid.HasMaximumColumn || !grid.HasMaximumRow)
        {
            throw fail($"{ElementLocation.Describe(grid)} lacks its position, cell size, or number of rows or columns.");
        }

        if (grid.MaximumRow > int.MaxValue || grid.MaximumColumn > int.MaxValue)
        {
            throw new IsoXmlLimitExceededException(
                $"The grid has {grid.MaximumRow} rows and {grid.MaximumColumn} columns; more than .NET can hold in memory.");
        }

        var zones = UniqueZones(task, out var duplicated);
        foreach (var zone in task.TreatmentZones.Where(z => z.HasCode && duplicated.Contains(z.Code)).GroupBy(z => z.Code).Select(g => g.ElementAt(1)))
        {
            diagnostics?.Add(Diagnostic.Create(
                IsoXmlDiagnostics.DuplicateTreatmentZoneCode, ElementLocation.For(zone), zone.Code, ElementLocation.Describe(task)));
        }

        var rows = (int)grid.MaximumRow;
        var columns = (int)grid.MaximumColumn;
        if (grid.Type == IsoGridType.Type1)
        {
            return new GridLayout(IsoGridType.Type1, rows, columns, 1, null, [], zones, duplicated);
        }

        if (grid.TreatmentZoneCode is not { } code)
        {
            throw fail($"{ElementLocation.Describe(grid)} is of type 2 but names no treatment zone.");
        }

        if (duplicated.Contains(code))
        {
            throw fail($"{ElementLocation.Describe(grid)} names the treatment zone {code}, which several zones of {ElementLocation.Describe(task)} have, so it is not known which one says what a cell holds.");
        }

        if (!zones.TryGetValue(code, out var template))
        {
            throw fail($"{ElementLocation.Describe(grid)} names the treatment zone {code}, which {ElementLocation.Describe(task)} does not have.");
        }

        var variables = template.ProcessDataVariables.ToArray();
        if (variables.Length == 0)
        {
            throw fail($"The treatment zone {code} of {ElementLocation.Describe(task)} has no process data variables, so a cell of the type 2 grid holds no value.");
        }

        if (variables.Length > MaxArraySize / 4)
        {
            throw new IsoXmlLimitExceededException($"The treatment zone {code} has {variables.Length} process data variables; more than .NET can hold in memory.");
        }

        return new GridLayout(IsoGridType.Type2, rows, columns, variables.Length * 4, template, variables, zones, duplicated);
    }

    /// <summary>The task's zones by code, leaving out codes that several zones have; those are returned in <paramref name="duplicated"/>.</summary>
    private static Dictionary<byte, IsoTreatmentZone> UniqueZones(IsoTask task, out HashSet<byte> duplicated)
    {
        var zones = new Dictionary<byte, IsoTreatmentZone>();
        duplicated = [];
        foreach (var zone in task.TreatmentZones.Where(z => z.HasCode))
        {
            if (!duplicated.Contains(zone.Code) && !zones.ContainsKey(zone.Code))
            {
                zones.Add(zone.Code, zone);
            }
            else
            {
                _ = duplicated.Add(zone.Code);
                _ = zones.Remove(zone.Code);
            }
        }

        return zones;
    }

    private static int ExpectedFileSize(GridLayout layout, IsoGrid grid)
    {
        var size = (ulong)layout.Rows * (ulong)layout.Columns;
        if (size > MaxArraySize || size * (ulong)layout.CellSize > MaxArraySize)
        {
            throw new IsoXmlLimitExceededException(string.Format(
                CultureInfo.InvariantCulture,
                "{0} has {1} rows × {2} columns of {3} bytes; more than .NET can hold in memory.",
                ElementLocation.Describe(grid),
                layout.Rows,
                layout.Columns,
                layout.CellSize));
        }

        return (int)(size * (ulong)layout.CellSize);
    }

    /// <summary>Reports, once per code, the cells of a type 1 grid that name a zone the task does not have.</summary>
    private static void ReportUnknownZones(IsoGrid grid, IsoTask task, GridLayout layout, byte[] data, List<Diagnostic> diagnostics)
    {
        var counts = new int[256];
        var first = new int[256];
        for (var i = 0; i < data.Length; i++)
        {
            var code = data[i];
            if (!layout.Zones.ContainsKey(code) && !layout.DuplicatedCodes.Contains(code) && counts[code]++ == 0)
            {
                first[code] = i;
            }
        }

        for (var code = 0; code < 256; code++)
        {
            if (counts[code] > 0)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.GridCellZoneMissing,
                    ElementLocation.For(grid),
                    counts[code],
                    code,
                    ElementLocation.Describe(task),
                    first[code] / layout.Columns,
                    first[code] % layout.Columns));
            }
        }
    }

    /// <summary>Checks that what the cells were made for still holds, and that every type 1 cell names a zone of the task.</summary>
    private static void CheckUnchanged(GridCells cells)
    {
        var grid = cells.Grid;
        var type = cells is ZoneGridCells ? IsoGridType.Type1 : IsoGridType.Type2;
        var changed =
            !grid.HasType || grid.Type != type
            || grid.MaximumRow != (uint)cells.Rows
            || grid.MaximumColumn != (uint)cells.Columns
            || (cells is ValueGridCells value && grid.TreatmentZoneCode != value.TemplateZone.Code);
        if (changed)
        {
            throw new InvalidOperationException(
                "The grid's type, rows, columns or treatment zone code changed since the cells were read or created.");
        }

        switch (cells)
        {
            case ZoneGridCells zones:
                foreach (var code in zones.UsedCodes())
                {
                    if (ZoneGridCells.ZoneOf(cells.Task, code) is null)
                    {
                        throw new InvalidOperationException(
                            $"A cell names the treatment zone {code}, which no zone or several zones of {ElementLocation.Describe(cells.Task)} have.");
                    }
                }

                break;
            case ValueGridCells values:
                if (!values.TemplateZone.ProcessDataVariables.SequenceEqual(values.Variables)
                    || !ReferenceEquals(values.TemplateZone.Parent, cells.Task)
                    || !ReferenceEquals(ZoneGridCells.ZoneOf(cells.Task, values.TemplateZone.Code), values.TemplateZone))
                {
                    throw new InvalidOperationException(
                        "The template zone or its process data variables changed since the cells were read or created.");
                }

                break;
        }
    }

    /// <summary>The name for a new grid file (the schema's pattern is GRD and five digits), chosen as for TimeLogs.</summary>
    private string FreeGridName() =>
        FreeNumberedName("GRD", TaskData.Tasks.SelectMany(t => t.Grids).Select(g => g.FileName), ".BIN");
}
