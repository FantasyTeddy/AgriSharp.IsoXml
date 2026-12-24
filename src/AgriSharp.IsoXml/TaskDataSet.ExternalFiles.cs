using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    private const string Codes = "BSN|CCG|CCT|CLD|CPC|CTP|CTR|DVC|FRM|OTQ|PDT|PFD|PGP|TSK|VPN|WKR";
    private static readonly Regex ExternalFileNameV3 = new("^(CCG|CCT|CLD|CPC|CTP|CTR|DVC|FRM|OTQ|PDT|PFD|PGP|TSK|VPN|WKR)[0-9]{5}$", RegexOptions.CultureInvariant);
    private static readonly Regex ExternalFileNameV4 = new("^(" + Codes + ")[0-9]{5}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The names of files that hold elements only <c>TASKDATA.XML</c> may hold, which the schema does not allow but
    /// real sets use; they are read, and their references reported as invalid.
    /// </summary>
    private static readonly Regex TaskDataOnlyFileName =
        new("^(AFE|TCC)[0-9]{5}$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>The names a loaded reference may use: any version's, in any case, as files are matched ignoring case.</summary>
    private static readonly Regex ExternalFileNameLoaded = new("^(" + Codes + ")[0-9]{5}$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Knows which element codes an external file can hold.</summary>
    private static readonly IsoExternalFileContents ExternalFileKinds = new();

    private readonly ExternalFilePlacement _placement;

    /// <summary>
    /// The names of the files next to a single XML file loaded by its path that are not part of the set; saving back
    /// must not overwrite them.
    /// </summary>
    private List<string> _namesNotInSet = [];

    /// <summary>
    /// The external files of the set (<c>XFR</c>), in the order of their references: each file that holds elements or
    /// content the library does not know, and each referenced file that is missing or cannot be read. Their elements
    /// are part of <see cref="TaskData"/>; see <see cref="GetExternalFile"/>. The list is a snapshot.
    /// </summary>
    /// <remarks>
    /// Each access works the list out from all top-level elements of the set; keep it in a variable instead of reading
    /// the property repeatedly.
    /// </remarks>
    public IReadOnlyList<TaskDataSetExternalFile> ExternalFiles
    {
        get
        {
            var snapshot = _placement.Snapshot(string.Empty);
            return _placement.Files
                .Where(f => snapshot.IsWritten(f, dropUnknown: false))
                .Select(f => new TaskDataSetExternalFile(f.Name, f.IsMissing ? $"The file '{f.FileName}' is missing." : f.UnreadableReason))
                .ToList();
        }
    }

    /// <summary>
    /// The external file an element is saved in, e.g. <c>TSK00001</c>, or <see langword="null"/> if it is saved in
    /// <c>TASKDATA.XML</c> itself. For an element inside another one, such as a TimeLog of a task, it is the file of the
    /// element in <see cref="TaskData"/> that holds it.
    /// </summary>
    /// <remarks>
    /// The placement belongs to the element object: an element removed from <see cref="TaskData"/> and added again keeps
    /// its file, while a copy made with <see cref="IsoElement.DeepClone"/>, like any new element, is saved in
    /// <c>TASKDATA.XML</c>.
    /// </remarks>
    /// <exception cref="ArgumentException">The element belongs to another set.</exception>
    public string? GetExternalFile(IsoElement element)
    {
        Guard.NotNull(element);
        return _placement.FileOf(TopLevelOf(element, nameof(element)))?.Name;
    }

    /// <summary>
    /// Places an element of <see cref="TaskData"/>, such as a task, in an external file, which is created if the set has
    /// none of this name. Saving writes the element to that file and references the file from <c>TASKDATA.XML</c>.
    /// </summary>
    /// <param name="element">
    /// An element directly in <see cref="TaskData"/> (or one to be added there) of a kind an external file can hold,
    /// such as a customer, farm or task.
    /// </param>
    /// <param name="fileName">
    /// The file name without extension: an external file of the set, or a new one named as the standard defines for the
    /// set's version, a type code such as <c>TSK</c> and five digits, e.g. <c>TSK00002</c>. By convention a file holds
    /// elements of the type its name starts with.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The element belongs to another element or set, or cannot be placed in an external file; or the name is not a
    /// valid external file name, is the name of another file of the set (see <see cref="Files"/>) or of a file next to
    /// it, or names an external file that is missing or cannot be read, or one removed since the last save.
    /// </exception>
    public void MoveToExternalFile(IsoElement element, string fileName)
    {
        Guard.NotNull(element);
        Guard.NotNull(fileName);
        CheckTopLevel(element, nameof(element));
        if (!ExternalFileKinds.IsKnownChildCode(element.ElementCode)
            || element is IsoAttachedFile or IsoTaskControllerCapabilities)
        {
            throw new ArgumentException($"An external file cannot hold a {element.ElementCode} element.", nameof(element));
        }

        var file = _placement.Find(fileName);
        if (file is null)
        {
            file = CreateExternalFile(fileName);
        }
        else if (file.IsReadable && file.OriginName is null && !_placement.Snapshot(string.Empty).IsWritten(file, dropUnknown: false))
        {
            // An emptied new file does not reserve its name, which another file of the set may have taken since.
            CheckNewExternalFileName(fileName, file.FileName);
        }

        if (!file.IsReadable)
        {
            throw new ArgumentException($"The external file '{file.FileName}' is missing or cannot be read, so no element can be added to it.", nameof(fileName));
        }

        _placement.Place(element, file);
    }

    /// <summary>Places an element of <see cref="TaskData"/> in <c>TASKDATA.XML</c> itself, where new elements are placed.</summary>
    /// <exception cref="ArgumentException">The element belongs to another element or set.</exception>
    public void MoveToTaskData(IsoElement element)
    {
        Guard.NotNull(element);
        CheckTopLevel(element, nameof(element));
        _placement.Place(element, null);
    }

    /// <summary>
    /// Removes an external file from the set: its elements are placed in <c>TASKDATA.XML</c> (elements the library does
    /// not know are added after the others), and its reference is dropped. Saving the set back to where it was loaded from deletes the file there. For a file that is missing or cannot be
    /// read, this also drops its reference (<c>XFR</c>), which is otherwise reported on every save; references to the
    /// elements the file held stay unresolved (<see cref="Diagnostics.IsoXmlDiagnostics.UnresolvedReference"/>).
    /// </summary>
    /// <param name="fileName">The file name without extension, e.g. <c>TSK00001</c>; case is ignored.</param>
    /// <returns>Whether the set had an external file of this name.</returns>
    /// <exception cref="InvalidOperationException">
    /// The file holds an element that an external file may not hold but <c>TASKDATA.XML</c> defines, such as an
    /// attached file (<c>AFE</c>); as unknown content of <c>TASKDATA.XML</c> it would be read as a known element. The set
    /// is unchanged.
    /// </exception>
    public bool RemoveExternalFile(string fileName)
    {
        Guard.NotNull(fileName);
        if (_placement.Find(fileName) is not { } file)
        {
            return false;
        }

        var unknown = file.IsReadable ? (file.Contents.ChildOrder?.OfType<XElement>() ?? []).Concat(file.Contents.AddedUnknownElements).ToList() : [];
        if (unknown.FirstOrDefault(e => TaskData.IsKnownChildCode(e.Name.LocalName)) is { } known)
        {
            throw new InvalidOperationException(
                $"The external file '{file.FileName}' holds a {known.Name.LocalName} element that TASKDATA.XML cannot hold as an unknown element, as it would be read as a known one.");
        }

        foreach (var element in _placement.Snapshot(string.Empty).ElementsOf(file))
        {
            _placement.Place(element, null);
        }

        foreach (var element in unknown)
        {
            TaskData.AddUnknownElement(element);
        }

        foreach (var reference in file.References)
        {
            _ = TaskData.ExternalFileReferences.Remove(reference);
        }

        _ = _placement.Files.Remove(file);
        if (file.OriginName is not null)
        {
            _placement.Removed.Add(file);
        }

        return true;
    }

    private ExternalFile CreateExternalFile(string fileName)
    {
        var pattern = TaskData.VersionMajor == IsoVersion.V3 ? ExternalFileNameV3 : ExternalFileNameV4;
        if (!pattern.IsMatch(fileName))
        {
            throw new ArgumentException(
                $"'{fileName}' is not a valid external file name: a type code such as TSK and five digits, e.g. TSK00001, without extension.",
                nameof(fileName));
        }

        var file = new ExternalFile(fileName);
        CheckNewExternalFileName(fileName, file.FileName);
        var reference = new IsoExternalFileReference { FileName = fileName, FileType = 1 };
        TaskData.ExternalFileReferences.Add(reference);
        file.References.Add(reference);
        _placement.Files.Add(file);
        return file;
    }

    /// <summary>Throws if a file of this name, which no external file of the set reserves, cannot be created.</summary>
    private void CheckNewExternalFileName(string fileName, string name)
    {
        if (FindFile(name) is { } other)
        {
            throw new ArgumentException(
                $"The set has a file '{other.RelativePath}' (see Files); remove it first to use '{fileName}' as an external file.", nameof(fileName));
        }

        CheckNotNextToSet(name, nameof(fileName));
        if (_placement.Removed.Any(f => string.Equals(f.FileName, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException($"The external file '{fileName}' was removed from the set; save the set before using the name again.", nameof(fileName));
        }
    }

    /// <summary>Throws if a file of this name lies next to a single XML file loaded by its path without being part of the set.</summary>
    private void CheckNotNextToSet(string name, string paramName)
    {
        if (NotNextToSetProblem(name) is { } problem)
        {
            throw new ArgumentException(problem, paramName);
        }
    }

    private string? NotNextToSetProblem(string name) =>
        _namesNotInSet.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) is { } existing
            ? $"A file '{existing}' lies next to the set's XML file without being part of the set; saving the set back would overwrite it."
            : null;

    private void CheckTopLevel(IsoElement element, string paramName)
    {
        if (element.Parent is null || ReferenceEquals(element.Parent, TaskData))
        {
            return;
        }

        throw new ArgumentException(
            element.Parent is IsoTaskData
                ? $"The {element.ElementCode} element belongs to another set."
                : $"The {element.ElementCode} element is part of a {element.Parent.ElementCode} element; only elements directly in TaskData are placed in files.",
            paramName);
    }

    /// <summary>The element directly in <see cref="TaskData"/> that holds <paramref name="element"/>, or the top of its tree.</summary>
    private IsoElement TopLevelOf(IsoElement element, string paramName)
    {
        var current = element;
        while (current.Parent is not null && !ReferenceEquals(current.Parent, TaskData))
        {
            current = current.Parent;
        }

        if (current is IsoTaskData)
        {
            throw new ArgumentException($"The {element.ElementCode} element belongs to another set.", paramName);
        }

        return current;
    }

    /// <summary>
    /// Whether a name is reserved for an external file of the set: one that is saved, still in the source the set was
    /// loaded from, or removed since and deleted there by the next save.
    /// </summary>
    private bool IsExternalFileName(string name)
    {
        var snapshot = _placement.Snapshot(string.Empty);
        return _placement.Files.Where(f => f.OriginName is not null || snapshot.IsWritten(f, dropUnknown: false))
            .Concat(_placement.Removed)
            .Any(f => string.Equals(name, f.FileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Moves the elements of the external files read with the set into the root's lists, where their references are,
    /// as if each reference were replaced by the content of its file.
    /// </summary>
    private static void MergeExternalFiles(ExternalFilePlacement placement)
    {
        var root = placement.Root;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var merged = new HashSet<ExternalFile>();
        var references = 0;
        foreach (var entry in root.ChildOrder ?? [])
        {
            if (entry is not string code)
            {
                continue;
            }

            if (!string.Equals(code, "XFR", StringComparison.Ordinal))
            {
                counts[code] = CountOf(code) + 1;
                continue;
            }

            var reference = placement.LoadedReferences[references++];
            if (placement.FileOfReference(reference) is { IsReadable: true } file && merged.Add(file))
            {
                Move(file.Contents.AttachedFiles, root.AttachedFiles, file);
                Move(file.Contents.BaseStations, root.BaseStations, file);
                Move(file.Contents.CodedCommentGroups, root.CodedCommentGroups, file);
                Move(file.Contents.CodedComments, root.CodedComments, file);
                Move(file.Contents.ColourLegends, root.ColourLegends, file);
                Move(file.Contents.CulturalPractices, root.CulturalPractices, file);
                Move(file.Contents.CropTypes, root.CropTypes, file);
                Move(file.Contents.Customers, root.Customers, file);
                Move(file.Contents.Devices, root.Devices, file);
                Move(file.Contents.Farms, root.Farms, file);
                Move(file.Contents.OperationTechniques, root.OperationTechniques, file);
                Move(file.Contents.Products, root.Products, file);
                Move(file.Contents.Partfields, root.Partfields, file);
                Move(file.Contents.ProductGroups, root.ProductGroups, file);
                Move(file.Contents.TaskControllerCapabilities, root.TaskControllerCapabilities, file);
                Move(file.Contents.Tasks, root.Tasks, file);
                Move(file.Contents.ValuePresentations, root.ValuePresentations, file);
                Move(file.Contents.Workers, root.Workers, file);
                if (file.Contents.GetChildElements().Any())
                {
                    throw new InvalidOperationException($"An element of '{file.FileName}' was not merged; every list of XFC must be merged.");
                }
            }
        }

        int CountOf(string code) => counts.TryGetValue(code, out var count) ? count : 0;

        void Move<T>(IsoList<T> from, IsoList<T> to, ExternalFile file)
            where T : IsoElement
        {
            if (from.Count == 0)
            {
                return;
            }

            var items = from.ToList();
            from.Clear();
            var code = items[0].ElementCode;
            var at = CountOf(code);
            for (var i = 0; i < items.Count; i++)
            {
                to.Insert(at + i, items[i]);
                placement.Place(items[i], file);
            }

            counts[code] = at + items.Count;
        }
    }

    /// <summary>
    /// Reports the external file references that are written with a name that is not an external file name
    /// (ISOX5018), or that name a file an earlier reference names (ISOX5017), as loading reports them.
    /// </summary>
    private void ReportReferenceNames(
        List<Diagnostic> diagnostics, string taskDataPath, Func<IsoExternalFileReference, bool> writesReference)
    {
        foreach (var reference in TaskData.ExternalFileReferences.Where(writesReference))
        {
            var name = reference.FileName;
            if (name.Length == 0)
            {
                continue;
            }

            if (!ExternalFileNameLoaded.IsMatch(name))
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.InvalidExternalFileName,
                    reference,
                    ElementLocation.For(reference, taskDataPath),
                    name));
            }

            // A file named for AFE or TCC is read, so its name can be invalid and referenced twice.
            if (_placement.FileOfReference(reference) is { } file
                && !ReferenceEquals(file.References[0], reference))
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.DuplicateExternalFileReference,
                    reference,
                    ElementLocation.For(reference, taskDataPath),
                    name + ".XML"));
            }
        }
    }

    /// <summary>
    /// The children of TASKDATA.XML to write, in order: elements, unknown elements and references to external files.
    /// </summary>
    /// <remarks>
    /// The layout as loaded is laid out with each external file expanded at its reference, and its element slots are
    /// filled from the lists in list order, as within one file; normalizing lays out the elements in list order, then
    /// the unknown elements. Merging writes every element and unknown element where it falls, and no reference.
    /// Otherwise elements placed in TASKDATA.XML are written where they fall, and the reference to an external file
    /// that holds elements where loading puts each of its elements back at its place in its list: after the elements
    /// of the same type that precede it and before those that follow it. The reference goes as near to the first of
    /// the file's elements as that allows; where one reference per file cannot express the order, as when a file's
    /// elements are not together in a list, it goes where the first of them is.
    /// </remarks>
    private List<object> TaskDataChildren(PlacementSnapshot snapshot, Func<IsoExternalFileReference, bool> writesReference, bool merge, bool normalize)
    {
        List<(object Value, ExternalFile? File)> sequence = normalize
            ? TaskData.GetChildElements().Select(e => (Value: (object)e, File: _placement.FileOf(e)))
                .Concat((TaskData.ChildOrder?.OfType<XElement>() ?? []).Select(e => ((object)e, (ExternalFile?)null)))
                .Concat(merge
                    ? _placement.Files.Where(f => f.IsReadable)
                        .SelectMany(f => (f.Contents.ChildOrder?.OfType<XElement>() ?? []).Concat(f.Contents.AddedUnknownElements))
                        .Select(e => ((object)e, (ExternalFile?)null))
                    : [])
                .ToList()
            : Layout();

        if (merge)
        {
            return sequence.Where(item => item.Value is not IsoExternalFileReference).Select(item => item.Value).ToList();
        }

        // Each element placed in TASKDATA.XML, unknown element and reference is a unit; so is each file with its elements.
        var units = new List<object?>();
        var fileUnits = new Dictionary<ExternalFile, int>();
        var elementUnits = new Dictionary<IsoElement, int>(PlacementSnapshot.ReferenceComparer.Instance);
        var furtherReferences = new List<(ExternalFile File, int Unit)>();
        foreach (var (value, inFile) in sequence)
        {
            switch (value)
            {
                case IsoExternalFileReference reference:
                    var referenced = _placement.FileOfReference(reference);
                    if (writesReference(reference)
                        && !(referenced is not null && ReferenceEquals(referenced.References[0], reference) && snapshot.ElementsOf(referenced).Count > 0))
                    {
                        if (referenced is not null)
                        {
                            furtherReferences.Add((referenced, units.Count));
                        }

                        units.Add(reference);
                    }

                    break;
                case IsoElement element when _placement.FileOf(element) is { } file:
                    if (!fileUnits.ContainsKey(file))
                    {
                        fileUnits.Add(file, units.Count);
                        units.Add(writesReference(file.References[0]) ? file.References[0] : null);
                    }

                    break;
                case IsoElement element:
                    elementUnits.Add(element, units.Count);
                    units.Add(element);
                    break;
                default:
                    if (inFile is null)
                    {
                        units.Add(value);
                    }

                    break;
            }
        }

        // The order of each list: every unit holding an element of the type comes after the units holding earlier ones.
        var successors = units.Select(_ => new List<int>()).ToList();
        var predecessors = new int[units.Count];
        foreach (var list in TaskData.GetChildElements().Where(e => e is not IsoExternalFileReference).GroupBy(e => e.ElementCode))
        {
            var seen = new HashSet<int>();
            var previous = -1;
            foreach (var element in list)
            {
                var unit = _placement.FileOf(element) is { } file ? fileUnits[file] : elementUnits[element];
                if (seen.Add(unit))
                {
                    if (previous >= 0)
                    {
                        successors[previous].Add(unit);
                        predecessors[unit]++;
                    }

                    previous = unit;
                }
            }
        }

        // Loading reads a file at its first reference, so a further reference to a file with elements comes after it.
        foreach (var (file, unit) in furtherReferences)
        {
            if (fileUnits.TryGetValue(file, out var fileUnit))
            {
                successors[fileUnit].Add(unit);
                predecessors[unit]++;
            }
        }

        // The earliest unit whose predecessors are written comes next; where none is, the order cannot be kept and the
        // earliest unit left comes next.
        var result = new List<object>();
        var done = new bool[units.Count];
        var ready = new SortedSet<int>(Enumerable.Range(0, units.Count).Where(i => predecessors[i] == 0));
        var earliest = 0;
        for (var count = 0; count < units.Count; count++)
        {
            int next;
            if (ready.Count > 0)
            {
                next = ready.Min;
                _ = ready.Remove(next);
            }
            else
            {
                while (done[earliest])
                {
                    earliest++;
                }

                next = earliest;
            }

            done[next] = true;
            if (units[next] is { } value)
            {
                result.Add(value);
            }

            foreach (var successor in successors[next])
            {
                if (!done[successor] && --predecessors[successor] == 0)
                {
                    _ = ready.Add(successor);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// The layout of the set as one document: TASKDATA.XML as loaded with each readable external file expanded at its
    /// first reference, its slots filled from the lists in list order, then the elements and references added since.
    /// Each item is an element (including references) or an unknown element, with the external file it lies in.
    /// </summary>
    private List<(object Value, ExternalFile? File)> Layout()
    {
        var slots = new List<(object Entry, ExternalFile? File)>();
        var expanded = new HashSet<ExternalFile>();
        var loaded = 0;
        foreach (var entry in TaskData.ChildOrder ?? [])
        {
            if (entry is not string code || !string.Equals(code, "XFR", StringComparison.Ordinal))
            {
                slots.Add((entry, null));
                continue;
            }

            var reference = _placement.LoadedReferences[loaded++];
            if (!TaskData.ExternalFileReferences.Contains(reference))
            {
                continue;
            }

            slots.Add((reference, null));
            if (_placement.FileOfReference(reference) is { IsReadable: true } file && expanded.Add(file))
            {
                slots.AddRange((file.Contents.ChildOrder ?? []).Select(e => (e, (ExternalFile?)file)));
                slots.AddRange(file.Contents.AddedUnknownElements.Select(e => ((object)e, (ExternalFile?)file)));
            }
        }

        var queues = new Dictionary<string, Queue<IsoElement>>(StringComparer.Ordinal);
        foreach (var element in TaskData.GetChildElements().Where(e => e is not IsoExternalFileReference))
        {
            if (!queues.TryGetValue(element.ElementCode, out var queue))
            {
                queues.Add(element.ElementCode, queue = new Queue<IsoElement>());
            }

            queue.Enqueue(element);
        }

        var layout = new List<(object Value, ExternalFile? File)>();
        foreach (var (entry, file) in slots)
        {
            if (entry is string code)
            {
                if (queues.TryGetValue(code, out var queue) && queue.Count > 0)
                {
                    layout.Add((queue.Dequeue(), file));
                }
            }
            else
            {
                layout.Add((entry, file));
            }
        }

        var placed = new HashSet<IsoExternalFileReference>(layout.Select(i => i.Value).OfType<IsoExternalFileReference>());
        layout.AddRange(TaskData.GetChildElements()
            .Where(e => e is IsoExternalFileReference reference ? !placed.Contains(reference) : queues[e.ElementCode].Contains(e))
            .Select(e => ((object)e, (ExternalFile?)null)));
        return layout;
    }

    /// <summary>
    /// Locates elements as loading and validation do: an element from an external file by its path in that file. Where
    /// the elements are placed is taken once, when first needed, so take a new locator after changing the set.
    /// </summary>
    private Func<IsoElement, DiagnosticLocation> Locator()
    {
        PlacementSnapshot? snapshot = null;
        return element => ElementLocation.For(element, TaskDataPath, snapshot ??= _placement.Snapshot(TaskDataFolder));
    }

    /// <summary>
    /// The path of TASKDATA.XML as loading names it in diagnostics, e.g. <c>TASKDATA/TASKDATA.XML</c> in a zip, or the name
    /// of a single XML file; <c>TASKDATA.XML</c> for a set that was not loaded.
    /// </summary>
    private string TaskDataPath => _taskDataOriginPath ?? TaskDataFileName;

    /// <summary>The folder of <see cref="TaskDataPath"/>, with a trailing <c>/</c>, or empty: where its external files are.</summary>
    private string TaskDataFolder => FolderOf(TaskDataPath);

    /// <summary>A file of the set, located as loading names it: in the folder of <see cref="TaskDataPath"/>.</summary>
    private DiagnosticLocation FileLocation(string relativePath) => new(TaskDataFolder + relativePath);
}

/// <summary>
/// An external file of a task data set (<c>XFR</c>), as it was when it was listed. Its elements are part of
/// <see cref="TaskDataSet.TaskData"/>.
/// </summary>
public sealed class TaskDataSetExternalFile
{
    internal TaskDataSetExternalFile(string name, string? unavailableReason)
    {
        Name = name;
        UnavailableReason = unavailableReason;
    }

    /// <summary>The file name without extension, as <c>TASKDATA.XML</c> references it, e.g. <c>TSK00001</c>.</summary>
    public string Name { get; }

    /// <summary>Whether the file was read; a file that is missing or cannot be read is kept as it is.</summary>
    public bool IsAvailable => UnavailableReason is null;

    /// <summary>Why the file is not available, or <see langword="null"/> if it is.</summary>
    public string? UnavailableReason { get; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>An external file of a set (<c>XFR</c>): its references, the content it was read with, and its state.</summary>
internal sealed class ExternalFile(string name)
{
    /// <summary>The name without extension, as the reference gives it, e.g. <c>TSK00001</c>.</summary>
    public string Name { get; } = name;

    /// <summary>The references to the file in <c>TASKDATA.XML</c>: normally one; more are written back as they were.</summary>
    public List<IsoExternalFileReference> References { get; } = [];

    /// <summary>The root element as read, which keeps the order of the elements and the file's unknown elements.</summary>
    public IsoExternalFileContents Contents { get; set; } = new();

    /// <summary>The name of the file next to TASKDATA.XML in the source the set was loaded from, if it is there.</summary>
    public string? OriginName { get; set; }

    /// <summary>The file name it is saved under.</summary>
    public string FileName => OriginName ?? Name + ".XML";

    /// <summary>The path of the file in the source it was read from, for an unreadable file that is copied unchanged.</summary>
    public string? SourcePath { get; set; }

    /// <summary>The length the source declares for the file.</summary>
    public long? DeclaredLength { get; set; }

    /// <summary>Whether the referenced file was not found.</summary>
    public bool IsMissing { get; set; }

    /// <summary>Why the file cannot be read, or <see langword="null"/>.</summary>
    public string? UnreadableReason { get; set; }

    /// <summary>The content of a file that cannot be parsed, if it could be read, to save it unchanged elsewhere.</summary>
    public ArraySegment<byte>? RawContent { get; set; }

    /// <summary>Whether the file was read into the model.</summary>
    public bool IsReadable => !IsMissing && UnreadableReason is null;

    /// <summary>Whether the file holds elements the library does not know, which are kept in it.</summary>
    public bool HasUnknownContent => Contents.ChildOrder?.Any(e => e is XElement) == true || Contents.AddedUnknownElements.Count > 0;
}

/// <summary>Where the top-level elements of a set are placed: which external file holds which element.</summary>
internal sealed class ExternalFilePlacement(IsoTaskData root)
{
    private readonly ConditionalWeakTable<IsoElement, ExternalFile> _files = new();

    public IsoTaskData Root { get; } = root;

    /// <summary>The external files, in the order of their references.</summary>
    public List<ExternalFile> Files { get; } = [];

    /// <summary>The external files removed from the set that are still in the source it was loaded from.</summary>
    public List<ExternalFile> Removed { get; } = [];

    /// <summary>The references as loaded, in the order of their slots in TASKDATA.XML.</summary>
    public List<IsoExternalFileReference> LoadedReferences { get; } = [];

    /// <summary>The file of a top-level element, or <see langword="null"/> for TASKDATA.XML.</summary>
    public ExternalFile? FileOf(IsoElement topLevel) =>
        _files.TryGetValue(topLevel, out var file) && Files.Contains(file) ? file : null;

    public ExternalFile? FileOfReference(IsoExternalFileReference reference) =>
        Files.FirstOrDefault(f => f.References.Any(r => ReferenceEquals(r, reference)));

    public ExternalFile? Find(string name) => Files.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    public void Place(IsoElement element, ExternalFile? file)
    {
        _ = _files.Remove(element);
        if (file is not null)
        {
            _files.Add(element, file);
        }
    }

    /// <summary>The placement of the elements now; <paramref name="folder"/> prefixes the paths of external files in diagnostics.</summary>
    public PlacementSnapshot Snapshot(string folder) => new(this, folder);
}

/// <summary>The placement of a set's top-level elements at one moment, with their positions in their files.</summary>
internal sealed class PlacementSnapshot : IElementPlacement
{
    private readonly Dictionary<IsoElement, ExternalLocation> _locations = new(ReferenceComparer.Instance);
    private readonly Dictionary<ExternalFile, List<IsoElement>> _elements = [];

    public PlacementSnapshot(ExternalFilePlacement placement, string folder)
    {
        var counts = new Dictionary<(ExternalFile?, string), int>();
        foreach (var element in placement.Root.GetChildElements())
        {
            var file = placement.FileOf(element);
            var key = (file, element.ElementCode);
            counts.TryGetValue(key, out var index);
            counts[key] = index + 1;
            _locations[element] = new ExternalLocation(file is null ? null : folder + file.FileName, index);
            if (file is not null)
            {
                if (!_elements.TryGetValue(file, out var list))
                {
                    _elements.Add(file, list = []);
                }

                list.Add(element);
            }
        }
    }

    /// <summary>The elements in the root's lists placed in <paramref name="file"/>, in list order.</summary>
    public IReadOnlyList<IsoElement> ElementsOf(ExternalFile file) => _elements.TryGetValue(file, out var list) ? list : [];

    /// <summary>
    /// Whether saving keeps the file (and its reference): it holds elements, or content the library does not know
    /// (unless that is dropped), or it is missing or cannot be read.
    /// </summary>
    public bool IsWritten(ExternalFile file, bool dropUnknown) =>
        !file.IsReadable || ElementsOf(file).Count > 0 || (!dropUnknown && file.HasUnknownContent);

    public ExternalLocation? Locate(IsoElement topLevel) => _locations.TryGetValue(topLevel, out var location) ? location : null;

    /// <summary>Compares elements by identity, also where a type overrides equality.</summary>
    internal sealed class ReferenceComparer : IEqualityComparer<IsoElement>
    {
        public static readonly ReferenceComparer Instance = new();

        public bool Equals(IsoElement? x, IsoElement? y) => ReferenceEquals(x, y);

        public int GetHashCode(IsoElement obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
