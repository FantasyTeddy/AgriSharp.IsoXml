using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// For each grid and point, the file it named when the set was loaded or its content was last stored: its own, the
    /// only existing file of the set that storing its content may replace. A renamed element does not take over a file
    /// of the set, one removed and added again keeps its file, and a file removed from the set and added again under
    /// that name is no longer its own.
    /// </summary>
    private readonly ConditionalWeakTable<IsoElement, OwnFile> _ownFiles = new();

    /// <summary>Records the file <paramref name="fileName"/> as the element's own, replacing the last.</summary>
    private void RememberOwnFile(IsoElement element, string fileName)
    {
        _ownFiles.Remove(element);
        var file = FindFile(fileName);
        _ownFiles.Add(element, new OwnFile(fileName, file is null ? null : new WeakReference<SetFile>(file)));
    }

    /// <summary>
    /// Checks that an element's binary file can be written without touching a file that belongs to something else:
    /// one another element names, or one of the set that is not recorded as the element's own.
    /// </summary>
    private void CheckOwnFileName(IsoElement element, string fileName)
    {
        if (FileNameProblem(fileName) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        var existing = FindFile(fileName);
        var own = _ownFiles.TryGetValue(element, out var recorded)
            && string.Equals(recorded.Name, fileName, StringComparison.OrdinalIgnoreCase)
            && recorded.File is { } weak
            && weak.TryGetTarget(out var file)
            && ReferenceEquals(file, existing);
        foreach (var reference in FileReferencesOf(TaskData))
        {
            if (!ReferenceEquals(reference.Element, element)
                && string.Equals(reference.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"The file '{fileName}' belongs to {ElementLocation.Describe(reference.Element)}.");
            }
        }

        if (!own && existing is not null)
        {
            throw new InvalidOperationException(
                $"The set already has a file '{fileName}' that is not the {(element is IsoGrid ? "grid" : "point")}'s "
                + $"own; to replace it, remove it first with Files.Remove(\"{fileName}\").");
        }
    }

    /// <summary>An element's own file: its name, and the file of the set it was then, if there was one.</summary>
    private sealed record OwnFile(string Name, WeakReference<SetFile>? File);

    /// <summary>
    /// The files the model references: the header and binary file of each TimeLog, the binary file of each grid, each
    /// binary point file, and each attached file. This is the only place that knows where such elements occur, so it
    /// must walk every place where one can; the names they use are also listed in ReportFilesNotNamed, which must name
    /// each kind of element here that has a numbered name (all but attached files). An element without a file name
    /// (reported as a missing attribute) references nothing. A name that cannot be a file name next to TASKDATA.XML is
    /// still listed, so that it is reported as missing; it never matches a file.
    /// </summary>
    private static IEnumerable<FileReference> FileReferencesOf(IsoTaskData root)
    {
        foreach (var attached in root.AttachedFiles)
        {
            if (attached.FileNameWithExtension.Length > 0)
            {
                yield return new FileReference(attached, attached.FileNameWithExtension, attached);
            }
        }

        foreach (var task in root.Tasks)
        {
            foreach (var timeLog in task.TimeLogs.Where(t => t.FileName.Length > 0))
            {
                yield return new FileReference(timeLog, timeLog.FileName + ".XML", LengthOf: null);
                yield return new FileReference(timeLog, timeLog.FileName + ".BIN", timeLog);
            }

            foreach (var grid in task.Grids.Where(g => g.FileName.Length > 0))
            {
                yield return new FileReference(grid, grid.FileName + ".BIN", grid);
            }
        }

        foreach (var point in PointsOf(root).Where(p => p.IsPointFile))
        {
            yield return new FileReference(point, point.FileName + ".BIN", point);
        }
    }

    /// <summary>The elements of a type that reference files, each once, in the order of <see cref="FileReferencesOf"/>.</summary>
    private IEnumerable<T> ReferencingElements<T>()
        where T : IsoElement =>
        FileReferencesOf(TaskData).Select(r => r.Element).OfType<T>().Distinct();

    /// <summary>
    /// Every point of the model: those of the treatment zones' polygons, then each partfield's (in its polygons, line
    /// strings and own points, then in its guidance groups' polygons and their patterns' line strings and polygons).
    /// </summary>
    private static IEnumerable<IsoPoint> PointsOf(IsoTaskData root)
    {
        var polygons = root.Tasks.SelectMany(t => t.TreatmentZones).SelectMany(z => z.Polygons);
        foreach (var point in polygons.SelectMany(p => p.LineStrings).SelectMany(l => l.Points))
        {
            yield return point;
        }

        foreach (var partfield in root.Partfields)
        {
            var lineStrings = partfield.Polygons.SelectMany(p => p.LineStrings).Concat(partfield.LineStrings);
            foreach (var point in lineStrings.SelectMany(l => l.Points).Concat(partfield.Points))
            {
                yield return point;
            }

            foreach (var group in partfield.GuidanceGroups)
            {
                var guidance = group.Polygons.SelectMany(p => p.LineStrings)
                    .Concat(group.Patterns.SelectMany(p => p.LineStrings.Concat(p.Polygons.SelectMany(polygon => polygon.LineStrings))));
                foreach (var point in guidance.SelectMany(l => l.Points))
                {
                    yield return point;
                }
            }
        }
    }

    /// <summary>Why a referenced name cannot be a file next to TASKDATA.XML, or <see langword="null"/> if it can.</summary>
    private static string? UnusableReason(string fileName) =>
        StoragePaths.UnportableReason(fileName)
        ?? (IsTaskDataName(fileName) ? "It is the name of the set's XML file." : null);

    /// <summary>The file a reference names, matched ignoring case; a set never has two names that differ only in case.</summary>
    private SetFile? FindReferencedFile(string fileName) => UnusableReason(fileName) is null ? FindFile(fileName) : null;

    /// <summary>The referenced files with a stated length, the file if the set has it, and its actual length if known.</summary>
    private IEnumerable<(FileReference Reference, SetFile? File, long? Actual)> StatedLengths() =>
        FileReferencesOf(TaskData)
            .Where(r => r.LengthOf?.FileLength is not null)
            .Select(r => FindReferencedFile(r.FileName) is { IsAvailable: true } file
                ? (r, file, Describe(file).Length)
                : (r, (SetFile?)null, (long?)null));

    /// <summary>Reports each referenced file the set does not contain: an error, as the set is incomplete.</summary>
    private void ReportMissingFiles(List<Diagnostic> diagnostics, string taskDataPath, IElementPlacement? placement)
    {
        foreach (var reference in FileReferencesOf(TaskData))
        {
            // A link list set in code gets its file only when the set is saved (a loaded one has its file, and a save
            // prepares the file before it reports missing files), so only ValidateAsync meets a link list without one.
            if (FindReferencedFile(reference.FileName) is not null || (_linkList is not null && IsLinkListName(reference.FileName)))
            {
                continue;
            }

            diagnostics.Add(MissingFileDiagnostic(
                reference.Element, reference.FileName, ElementLocation.For(reference.Element, taskDataPath, placement)));
        }
    }

    /// <summary>
    /// Reports the files of the set named as a grid's, a TimeLog's or a binary point file's that no element names, e.g.
    /// one left when its element was removed.
    /// </summary>
    private void ReportFilesNotNamed(List<Diagnostic> diagnostics)
    {
        // The elements of an external file that is missing or cannot be read may name such files.
        if (_placement.Files.Any(f => !f.IsReadable))
        {
            return;
        }

        var named = new HashSet<string>(
            FileReferencesOf(TaskData).Select(r => r.FileName), StringComparer.OrdinalIgnoreCase);
        foreach (var file in SetFiles)
        {
            if (IsElementFileName(file.RelativePath) && !named.Contains(file.RelativePath))
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.FileNotNamed, FileLocation(file.RelativePath), file.RelativePath));
            }
        }

        // GRDnnnnn.BIN, PNTnnnnn.BIN, TLGnnnnn.BIN and TLGnnnnn.XML: the numbered names of the elements
        // FileReferencesOf walks, attached files aside.
        static bool IsElementFileName(string name)
        {
            if (name.Length != 12 || name[8] != '.')
            {
                return false;
            }

            var code = name.Substring(0, 3).ToUpperInvariant();
            var extension = name.Substring(9).ToUpperInvariant();
            return name.Substring(3, 5).All(c => c is >= '0' and <= '9')
                && (extension == "BIN" ? code is "GRD" or "PNT" or "TLG" : extension == "XML" && code == "TLG");
        }
    }

    /// <summary>The error about a file an element references that the set does not contain.</summary>
    private static Diagnostic MissingFileDiagnostic(IsoElement element, string fileName, DiagnosticLocation location)
    {
        var reason = UnusableReason(fileName)?.TrimEnd('.');
        return Diagnostic.Create(
            IsoXmlDiagnostics.ReferencedFileMissing,
            element,
            location,
            ElementLocation.Describe(element),
            fileName,
            reason is null ? MissingFileRemedy.AddOrRemove : MissingFileRemedy.InvalidName,
            reason);
    }

    /// <summary>The error about a file of the set that cannot be used, as validation reports it.</summary>
    private Diagnostic UnavailableFileDiagnostic(SetFile file) =>
        Diagnostic.Create(IsoXmlDiagnostics.FileUnavailable, FileLocation(file.RelativePath), file.RelativePath, file.UnavailableReason);

    /// <summary>Reports each stated length that does not match its file: a warning, as the file may be damaged.</summary>
    private void ReportLengthMismatches(List<Diagnostic> diagnostics, string taskDataPath, IElementPlacement? placement)
    {
        foreach (var (reference, file, actual) in StatedLengths())
        {
            if (actual is { } length && length != reference.LengthOf!.FileLength)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.FileLengthMismatch,
                    reference.Element,
                    ElementLocation.For(reference.Element, taskDataPath, placement),
                    ElementLocation.Describe(reference.Element),
                    reference.LengthOf.FileLength!.Value,
                    file!.RelativePath,
                    length));
            }
        }
    }

    /// <summary>
    /// Sets each stated length to the actual length of its file, where it is known and can be stated. Returns a function
    /// that undoes this, for a save that fails while it is prepared. The link list's length is kept: the save has
    /// written the link list into its file already, and the length must match that.
    /// </summary>
    private Action CorrectStatedLengths()
    {
        var undo = new List<Action>();
        foreach (var (reference, _, actual) in StatedLengths().ToList())
        {
            if (actual is { } length && length != reference.LengthOf!.FileLength && length <= MaxStatedLength)
            {
                var lengthOf = reference.LengthOf;
                if (_linkList is not null && IsLinkListName(reference.FileName))
                {
                    lengthOf.FileLength = (uint)length;
                    continue;
                }

                var stated = lengthOf.FileLength;
                var raw = reference.Element.RememberRawValues();
                lengthOf.FileLength = (uint)length;
                undo.Add(() =>
                {
                    lengthOf.FileLength = stated;
                    raw();
                });
            }
        }

        undo.Reverse();
        return () => undo.ForEach(u => u());
    }

    /// <summary>The largest length the standard allows in a file length attribute.</summary>
    private const long MaxStatedLength = 4294967294;

    /// <summary>
    /// The files next to a single XML file loaded by its path that it references, matched ignoring case (an exact match
    /// first). Other files next to it are not part of the set.
    /// </summary>
    private static List<SetFile> ReferencedFilesNextTo(IsoTaskData root, IReadOnlyList<string> namesNextTo)
    {
        var files = new List<SetFile>();
        foreach (var name in FileReferencesOf(root).Select(r => r.FileName).Where(n => UnusableReason(n) is null))
        {
            if (files.Any(f => string.Equals(f.RelativePath, name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var match = namesNextTo.FirstOrDefault(n => string.Equals(n, name, StringComparison.Ordinal))
                ?? namesNextTo.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                files.Add(new SetFile(match, match, declaredLength: null));
            }
        }

        return files;
    }

    /// <summary>A file that an element references.</summary>
    /// <param name="Element">The element, e.g. a TLG.</param>
    /// <param name="FileName">The file name with extension, as the element names it.</param>
    /// <param name="LengthOf">The element, if its file length attribute refers to this file.</param>
    private readonly record struct FileReference(IsoElement Element, string FileName, IStatesFileLength? LengthOf);
}
