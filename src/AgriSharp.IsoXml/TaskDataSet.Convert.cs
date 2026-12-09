using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Conversion;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// Converts the set to another ISOXML version, in place: what means the same in both versions is changed, and what
    /// would need an interpretation is refused; e.g. <c>var result = await set.ConvertAsync(IsoVersion.V3);</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The differences are those of the schemas (TaskFile V3-3 and V4-3). Converting to version 3 removes the elements
    /// and attributes that only version 4 defines (attached files with the files they name, base stations, control
    /// assignments, guidance with its point files, product relations, task controller capabilities, the link list, IDs
    /// of polygons, line strings and points, and others), each reported as <see cref="IsoXmlDiagnostics.RemovedByConversion"/>;
    /// clears the control source flag of device process data (<see cref="IsoXmlDiagnostics.ValueChangedByConversion"/>);
    /// and writes the points of binary point files into the task data (<see cref="IsoXmlDiagnostics.PointFileInlined"/>).
    /// Converting to version 4 rounds coordinates read with more than 9 fraction digits
    /// (<see cref="IsoXmlDiagnostics.CoordinatesRounded"/>). The version becomes <paramref name="version"/>.3.
    /// </para>
    /// <para>
    /// A value the target version does not define, such as the task status <see cref="IsoTaskStatus.Template"/> for
    /// version 3, is not replaced by another: it is reported (<see cref="IsoXmlDiagnostics.ValueNotInTargetVersion"/>),
    /// and so is anything else that cannot be converted (<see cref="IsoXmlDiagnostics.CannotBeConverted"/>), such as an
    /// allocation stamp with two positions or an external file that cannot be read. Then nothing changes, and the other
    /// diagnostics describe what the conversion would change: set a value the target version defines, or remove the
    /// element, and convert again. To keep the set as it is and have the converted one too, convert a copy, e.g. one
    /// saved to a <see cref="Storage.MemoryTaskDataStore"/> and loaded again. A set whose own version is neither 3 nor 4 is not
    /// converted (<see cref="IsoXmlDiagnostics.SourceVersionNotSupported"/>), as what converting it changes is not known.
    /// </para>
    /// <para>
    /// To see what a conversion would change before changing anything, use <see cref="PreviewConversionAsync"/>.
    /// <see cref="ConversionOptions.Strict"/> refuses a conversion that would lose content, but applies one that reports
    /// only information, such as rounded coordinates or inlined point files.
    /// </para>
    /// <para>
    /// A change made to many elements, such as an attribute removed from every point, is reported once, at the first of
    /// them, with their number; what is refused is reported for each element.
    /// </para>
    /// <para>
    /// Content the library does not know, TimeLogs and grids are not changed. Converting to the set's own version
    /// changes nothing. Do not change the set while the conversion runs: it reads the point files before it changes
    /// anything.
    /// </para>
    /// </remarks>
    /// <param name="version">The version to convert to: <see cref="IsoVersion.V3"/> or <see cref="IsoVersion.V4"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What changed, or why nothing did.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not 3 or 4.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">
    /// <see cref="ConversionOptions.Strict"/> is set and the conversion would lose content or is refused; nothing changed.
    /// </exception>
    /// <exception cref="IsoXmlLimitExceededException">A point file is larger than <see cref="LoadOptions.MaxSetSize"/> allows; nothing changed.</exception>
    /// <exception cref="System.IO.IOException">A point file cannot be read; nothing changed.</exception>
    /// <exception cref="UnauthorizedAccessException">A point file cannot be read, as access to it is denied; nothing changed.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    /// <seealso cref="ConversionOptions"/>
    public Task<ConversionResult> ConvertAsync(IsoVersion version, ConversionOptions? options = null, CancellationToken cancellationToken = default) =>
        ConvertCoreAsync(version, options ?? ConversionOptions.Default, apply: true, cancellationToken);

    /// <summary>
    /// Reports what converting the set to <paramref name="version"/> with <see cref="ConvertAsync"/> would change, without
    /// changing anything.
    /// </summary>
    /// <remarks>
    /// The result holds the diagnostics that <see cref="ConvertAsync"/> would report, worded as for a conversion: what
    /// would be removed, changed, written inline or rounded, and what would be refused (errors; then converting would
    /// change nothing). <see cref="ConversionOptions"/> do not apply: a preview never throws for what it reports.
    /// Previewing a conversion to version 3 reads the point files into memory, as converting does. Do not change the set
    /// while the preview runs. A conversion made after changing the set may report differently.
    /// </remarks>
    /// <param name="version">The version to convert to: <see cref="IsoVersion.V3"/> or <see cref="IsoVersion.V4"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What converting would change, or why it would not.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not 3 or 4.</exception>
    /// <exception cref="IsoXmlLimitExceededException">A point file is larger than <see cref="LoadOptions.MaxSetSize"/> allows.</exception>
    /// <exception cref="System.IO.IOException">A point file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">A point file cannot be read, as access to it is denied.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    public Task<ConversionResult> PreviewConversionAsync(IsoVersion version, CancellationToken cancellationToken = default) =>
        ConvertCoreAsync(version, ConversionOptions.Default, apply: false, cancellationToken);

    private async Task<ConversionResult> ConvertCoreAsync(IsoVersion version, ConversionOptions options, bool apply, CancellationToken cancellationToken)
    {
        if (version is not (IsoVersion.V3 or IsoVersion.V4))
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, "A set can be converted to version 3 or 4.");
        }

        if (TaskData.VersionMajor == version)
        {
            return new ConversionResult([]);
        }

        if (TaskData.VersionMajor is not (IsoVersion.V3 or IsoVersion.V4))
        {
            var source = TaskData.GetRawValue("VersionMajor") ?? ((int)TaskData.VersionMajor).ToString(CultureInfo.InvariantCulture);
            Diagnostic[] refused =
            [
                Diagnostic.Create(
                    IsoXmlDiagnostics.SourceVersionNotSupported, TaskData, ElementLocation.For(TaskData, TaskDataPath), source, (int)version),
            ];
            return options.Strict
                ? throw new IsoXmlDiagnosticsException("Converting the task data set is not possible; nothing changed.", refused)
                : new ConversionResult(refused);
        }

        var inlined = version < IsoVersion.V4
            ? await ReadPointFilesAsync(version, cancellationToken).ConfigureAwait(false)
            : new Dictionary<IsoPoint, InlinedPoints>(PlacementSnapshot.ReferenceComparer.Instance);
        var plan = new ConversionPlan(
            version, TaskDataPath, _placement.Snapshot(TaskDataFolder), p => inlined.TryGetValue(p, out var points) && !points.Failed ? points.Points.Count : 1);
        PlanSet(plan, inlined);
        var diagnostics = plan.Diagnostics;

        if (options.Strict && diagnostics.Any(d => d.Severity != DiagnosticSeverity.Info))
        {
            throw new IsoXmlDiagnosticsException("Converting the task data set would lose content or is not possible; nothing changed.", diagnostics);
        }

        if (apply && !plan.IsRefused)
        {
            foreach (var action in plan.Actions)
            {
                action();
            }

            TaskData.VersionMajor = version;
            TaskData.VersionMinor = 3;
        }

        return new ConversionResult(diagnostics);
    }

    private void PlanSet(ConversionPlan plan, Dictionary<IsoPoint, InlinedPoints> inlined)
    {
        foreach (var file in _placement.Files.Where(f => !f.IsReadable))
        {
            plan.Refuse(null, new DiagnosticLocation(file.FileName), $"The external file '{file.FileName}'", ConversionRefusal.ExternalFileUnreadable);
        }

        var removesLinkList = plan.Target < IsoVersion.V4 && (_linkList is not null || _linkListUnreadable is not null);
        if (removesLinkList)
        {
            var path = LinkListPath();
            plan.Report(IsoXmlDiagnostics.RemovedByConversion, new DiagnosticLocation(path), $"The link list '{path}'", (int)plan.Target);
            plan.Add(() => LinkList = null);
        }

        TaskData.PlanConversion(plan);
        PlanChildren(plan, TaskData, inlined, removesLinkList);

        if (plan.RoundedCount > 0)
        {
            plan.Report(IsoXmlDiagnostics.CoordinatesRounded, new DiagnosticLocation(TaskDataPath), plan.RoundedCount);
        }
    }

    private void PlanChildren(ConversionPlan plan, IsoElement element, Dictionary<IsoPoint, InlinedPoints> inlined, bool removesLinkList)
    {
        foreach (var child in element.GetChildElements().ToList())
        {
            if (child.ElementSince > plan.Target)
            {
                PlanRemoval(plan, child, removesLinkList);
                continue;
            }

            if (child is IsoPoint { IsPointFile: true } point && inlined.TryGetValue(point, out var points))
            {
                PlanInlining(plan, point, points);
                continue;
            }

            child.PlanConversion(plan);
            PlanChildren(plan, child, inlined, removesLinkList);
        }
    }

    /// <summary>Plans removing an element that the target version does not define, with the files only it names.</summary>
    private void PlanRemoval(ConversionPlan plan, IsoElement element, bool removesLinkList)
    {
        if (element is IsoAttachedFile attached)
        {
            if (removesLinkList && IsLinkListName(attached.FileNameWithExtension))
            {
                // Removed with the link list it announces.
                return;
            }

            plan.RemoveElement(element, $"Element {ElementLocation.Describe(element)} '{attached.FileNameWithExtension}', with its file,", "files");
            if (FindReferencedFile(attached.FileNameWithExtension) is { } file)
            {
                plan.Add(() => RemoveFile(file.RelativePath));
            }

            return;
        }

        // The point files of the points it holds, such as those of guidance patterns: version 3 has none, so every
        // point file left in the set is written inline and removed, and these are not used any more.
        var pointFiles = element.GetDescendantElements()
            .OfType<IsoPoint>()
            .Where(p => p.IsPointFile)
            .Select(p => FindReferencedFile(p.FileName + ".BIN"))
            .OfType<SetFile>()
            .Distinct()
            .ToList();
        var files = pointFiles.Count switch
        {
            0 => string.Empty,
            1 => $", with the point file '{pointFiles[0].RelativePath}',",
            _ => $", with the point files {string.Join(", ", pointFiles.Select(f => $"'{f.RelativePath}'"))},",
        };
        plan.RemoveElement(element, $"Element {ElementLocation.Describe(element)}{files}", pointFiles.Count > 0 ? "point files" : null);
        foreach (var file in pointFiles)
        {
            plan.Add(() => RemoveFile(file.RelativePath));
        }
    }

    private void PlanInlining(ConversionPlan plan, IsoPoint point, InlinedPoints points)
    {
        var fileName = point.FileName + ".BIN";
        if (points.Failed)
        {
            // The list could not be read: reported once, with its first point file.
            if (points.Failure is { } failure)
            {
                plan.Refuse(point, failure.Location ?? plan.LocationOf(point), ElementLocation.Describe(point), ConversionRefusal.PointFileUnreadable, failure.Reason);
            }

            return;
        }

        foreach (var problem in points.Problems)
        {
            plan.Add(problem);
        }

        // The library cannot change the points of a point file: the point that names it is replaced or removed.
        var newerTypes = points.Points.Select(p => p.Type).OfType<IsoPointType>().Distinct().Where(t => IsoPointTypeConverter.GetSince(t) > plan.Target).ToList();
        if (newerTypes.Count > 0)
        {
            var types = string.Join(", ", newerTypes.Select(t => $"{t} ({IsoPointTypeConverter.Format(t)})"));
            plan.Refuse(point, ConversionRefusal.PointTypesNotInTarget, fileName, types);
        }

        if (points.Points.Any(p => p.Type is null))
        {
            plan.Refuse(point, plan.LocationOf(point), $"A point of the point file '{fileName}'", ConversionRefusal.PointWithoutType);
        }

        // What the point that names the file holds besides its points: they replace it.
        var target = (int)plan.Target;
        if (point.Id is not null)
        {
            plan.ReportRemovedAttribute(point, point.AttributeName("G"));
        }

        if (point.GetUnknownAttributes().Count > 0 || point.GetUnknownElements().Count > 0)
        {
            plan.Repeated(
                IsoXmlDiagnostics.RemovedByConversion,
                "unknown content PNT",
                point,
                [$"Unknown content of {ElementLocation.Describe(point)}", target],
                (count, _) => [$"Unknown content of {count} PNT elements", target]);
        }

        if (points.HasAccuracies)
        {
            plan.Repeated(
                IsoXmlDiagnostics.RemovedByConversion,
                "point file accuracies",
                point,
                [$"{Accuracies(point)} of the points of the point file '{fileName}'", target],
                (count, _) => [$"{Accuracies(point)} of the points of {count} point files", target]);
        }

        plan.Repeated(
            IsoXmlDiagnostics.PointFileInlined,
            "point files",
            point,
            [$"{Points(points.Points.Count)} of the point file '{fileName}'"],
            (count, total) => [$"{Points(total)} of {count} point files"],
            points.Points.Count);

        static string Points(int count) => count == 1 ? "The point" : $"The {count} points";

        static string Accuracies(IsoPoint point) => $"The accuracies {point.AttributeName("H")} and {point.AttributeName("I")}";
        var list = points.List;
        plan.Add(() =>
        {
            var index = list.IndexOf(point);
            if (index < 0)
            {
                return;
            }

            list.RemoveAt(index);
            foreach (var inlinedPoint in points.Points)
            {
                list.Insert(index++, inlinedPoint);
            }

            if (FindReferencedFile(fileName) is { } file)
            {
                _ = RemoveFile(file.RelativePath);
            }
        });
    }

    /// <summary>Reads the points of every point file that the conversion to version 3 writes into the task data.</summary>
    private async Task<Dictionary<IsoPoint, InlinedPoints>> ReadPointFilesAsync(IsoVersion target, CancellationToken cancellationToken)
    {
        var inlined = new Dictionary<IsoPoint, InlinedPoints>(PlacementSnapshot.ReferenceComparer.Instance);
        var locate = Locator();
        foreach (var list in PointListsOf(TaskData, target))
        {
            var pointFiles = list.Where(p => p.IsPointFile).ToList();
            if (pointFiles.Count == 0)
            {
                continue;
            }

            PointList read;
            try
            {
                read = await ReadPointsCoreAsync(list, cancellationToken, locate: locate).ConfigureAwait(false);
            }
            catch (IsoXmlFormatException e)
            {
                // Reported once, with the first point file of the list.
                var failure = new ReadFailure(e.Location, e.Message.TrimEnd('.'));
                foreach (var point in pointFiles)
                {
                    inlined[point] = new InlinedPoints(list, [], [], false, ReferenceEquals(point, pointFiles[0]) ? failure : null, Failed: true);
                }

                continue;
            }

            // Problems reading the list are reported once, with its first point file.
            var problems = read.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            foreach (var point in pointFiles)
            {
                var records = Enumerable.Range(0, read.Count).Where(i => ReferenceEquals(read.SourceOf(i), point)).Select(i => read[i]).ToList();
                inlined[point] = new InlinedPoints(
                    list,
                    records.Select(r => new IsoPoint
                    {
                        Type = r.Type,
                        Designator = point.Designator,
                        Latitude = r.Latitude,
                        Longitude = r.Longitude,
                        Height = r.Height,
                        Colour = r.Colour,
                    }).ToList(),
                    problems.ToList(),
                    records.Any(r => r.HorizontalAccuracy is not null || r.VerticalAccuracy is not null),
                    null,
                    Failed: false);
                problems.Clear();
            }
        }

        return inlined;
    }

    /// <summary>The point lists of line strings and partfields, outside elements the target version does not define.</summary>
    private static IEnumerable<IsoList<IsoPoint>> PointListsOf(IsoElement element, IsoVersion target)
    {
        foreach (var child in element.GetChildElements())
        {
            if (child.ElementSince > target)
            {
                continue;
            }

            if (child is IsoLineString lineString)
            {
                yield return lineString.Points;
            }
            else if (child is IsoPartfield partfield)
            {
                yield return partfield.Points;
            }

            foreach (var list in PointListsOf(child, target))
            {
                yield return list;
            }
        }
    }

    /// <summary>Why the point files of a list cannot be read, and where.</summary>
    private sealed record ReadFailure(DiagnosticLocation? Location, string Reason);

    /// <summary>
    /// The points that replace a point file in its list, and the problems reading it. <see cref="Failed"/>: the list
    /// could not be read; its <see cref="Failure"/> is reported with its first point file.
    /// </summary>
    private sealed record InlinedPoints(
        IsoList<IsoPoint> List, List<IsoPoint> Points, List<Diagnostic> Problems, bool HasAccuracies, ReadFailure? Failure, bool Failed);
}
