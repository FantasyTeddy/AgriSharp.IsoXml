using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Grids;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Validation;

/// <summary>
/// Each grid matches its layout: a grid of type 1 is in a task with treatment zones, a grid of type 2 names a
/// treatment zone of its task that has process data variables,
/// and its binary file is rows × columns × the size of a cell long (1 byte for type 1, 4 bytes per process data
/// variable of the zone for type 2). The cells are not read. Treatment zone codes that several zones of a task with
/// grids have are reported too, as they name no zone, and so are a task with more than one grid and a grid whose file
/// another element also names.
/// </summary>
/// <remarks>
/// Source (implementations; none cites the standard for the check): for the zones of a grid of type 1, isoxml-go
/// <c>GridCells</c> and IO-Tool (sdsd <c>Grid</c>) refuse a task without them; for the size, isoxml-go <c>Grid.DecodeCells</c>, isoxml-dotnet
/// <c>ISOGridFile</c> and isoxml-js <c>Grid</c> require exactly this size, counting every process data variable of the
/// zone; IO-Tool (sdsd <c>Grid</c>) reports short files and counts only the variables with the value 0. Left to the
/// checks that report them: a grid without a type of 1 or 2; for the size, a grid without rows or columns, without a
/// file name, or whose file is missing, unavailable or of unknown length. That a task has at most one grid, and each
/// grid a file of its own, is official (ISO 11783-10, Annex D.27).
/// </remarks>
internal sealed class GridLayoutRule : ISemanticRule
{
    public Task CheckAsync(SemanticContext context, CancellationToken cancellationToken)
    {
        Check(context);
        return Task.CompletedTask;
    }

    private static void Check(SemanticContext context)
    {
        foreach (var task in context.TaskData.Tasks)
        {
            if (task.Grids.Count == 0)
            {
                continue;
            }

            for (var i = 1; i < task.Grids.Count; i++)
            {
                context.Report(
                    IsoXmlDiagnostics.TaskHasSeveralGrids,
                    task.Grids[i],
                    ElementLocation.Describe(task.Grids[i]),
                    ElementLocation.Describe(task),
                    task.Grids.Count);
            }

            var zones = GridZones.Unique(task, out var duplicated);
            GridZones.ReportDuplicates(task, duplicated, context.Report);
            foreach (var grid in task.Grids)
            {
                if (CellSize(context, task, grid, zones, duplicated) is { } cellSize)
                {
                    CheckFileSize(context, grid, cellSize);
                }
            }
        }

        CheckOwnFiles(context);
    }

    /// <summary>Reports each grid whose file another element names too, once, with the first such element.</summary>
    private static void CheckOwnFiles(SemanticContext context)
    {
        var namedBy = new Dictionary<string, List<IsoElement>>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var (element, fileName) in context.FileReferences)
        {
            if (!namedBy.TryGetValue(fileName, out var elements))
            {
                namedBy.Add(fileName, elements = []);
            }

            if (!elements.Contains(element))
            {
                elements.Add(element);
            }
        }

        foreach (var (element, fileName) in context.FileReferences)
        {
            if (element is IsoGrid grid && namedBy[fileName].Find(e => !ReferenceEquals(e, grid)) is { } other)
            {
                context.Report(IsoXmlDiagnostics.GridFileShared, grid, fileName, Named(grid), Named(other));
            }
        }
    }

    /// <summary>An element's code and ID; for one without an ID, also those of the nearest ancestor with one.</summary>
    private static string Named(IsoElement element)
    {
        var named = ElementLocation.Describe(element);
        if (element.ReferenceId is null)
        {
            for (var parent = element.Parent; parent is not null; parent = parent.Parent)
            {
                if (parent.ReferenceId is not null)
                {
                    return $"{named} of {ElementLocation.Describe(parent)}";
                }
            }
        }

        return named;
    }

    /// <summary>The size of a cell of the grid, or <see langword="null"/> if it is not known; reports an unusable zone.</summary>
    private static int? CellSize(
        SemanticContext context, IsoTask task, IsoGrid grid, Dictionary<byte, IsoTreatmentZone> zones, HashSet<byte> duplicated)
    {
        if (!grid.HasType || grid.Type is not (IsoGridType.Type1 or IsoGridType.Type2))
        {
            return null;
        }

        var described = $"{ElementLocation.Describe(grid)} of {ElementLocation.Describe(task)}";
        if (grid.Type == IsoGridType.Type1)
        {
            if (task.TreatmentZones.Count == 0)
            {
                context.Report(IsoXmlDiagnostics.GridZoneUnusable, grid, described, 1, GridZoneProblem.NoTreatmentZones, null);
            }

            // The file size does not depend on the zones.
            return 1;
        }

        if (grid.TreatmentZoneCode is not { } code)
        {
            context.Report(IsoXmlDiagnostics.GridZoneUnusable, grid, described, 2, GridZoneProblem.NoZoneCode, null);
            return null;
        }

        if (duplicated.Contains(code))
        {
            // Reported as a duplicated code.
            return null;
        }

        if (!zones.TryGetValue(code, out var zone))
        {
            context.Report(IsoXmlDiagnostics.GridZoneUnusable, grid, described, 2, GridZoneProblem.ZoneMissing, code);
            return null;
        }

        if (zone.ProcessDataVariables.Count == 0)
        {
            context.Report(IsoXmlDiagnostics.GridZoneUnusable, grid, described, 2, GridZoneProblem.ZoneWithoutVariables, code);
            return null;
        }

        return 4 * zone.ProcessDataVariables.Count;
    }

    private static void CheckFileSize(SemanticContext context, IsoGrid grid, int cellSize)
    {
        if (!grid.HasMaximumRow || !grid.HasMaximumColumn || grid.FileName.Length == 0
            || context.FindFile(grid.FileName + ".BIN") is not { IsAvailable: true, Length: { } length } file)
        {
            return;
        }

        var expected = new BigInteger(grid.MaximumRow) * grid.MaximumColumn * cellSize;
        if (length != expected)
        {
            context.Report(
                IsoXmlDiagnostics.GridFileSizeMismatch, grid, file.Name, length, grid.MaximumRow, grid.MaximumColumn, cellSize, expected);
        }
    }
}
