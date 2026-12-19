using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml;

/// <summary>
/// A task data set: the <c>TASKDATA.XML</c> and the other files that belong to it, such as TimeLogs and grids.
/// </summary>
/// <remarks>
/// <para>
/// A loaded set reads its other files from its source when they are needed: by every save and every read of
/// a TimeLog or other file. The source must therefore stay available as long as the set is used, and a source
/// stream must stay open. Load with <see cref="LoadOptions.Detach"/> to copy all files into memory instead.
/// </para>
/// <para>
/// The other files are those directly next to <c>TASKDATA.XML</c>; subfolders are not part of the set.
/// <see cref="Files"/> lists them, reads them, and adds, replaces or removes them.
/// When a single XML file is loaded by its path, only the files it references belong to the set: the files of its
/// TimeLogs (<c>TLG</c>), grids (<c>GRD</c>) and attached files (<c>AFE</c>), and its external files.
/// </para>
/// <para>
/// External files (<c>XFR</c>, e.g. <c>TSK00001.XML</c>) hold elements of <see cref="TaskData"/> outside
/// <c>TASKDATA.XML</c>. Their elements are read into <see cref="TaskData"/> where they are referenced, and saving
/// writes each one back to its file (see <see cref="ExternalFiles"/>, <see cref="GetExternalFile"/>,
/// <see cref="MoveToExternalFile"/> and <see cref="SaveOptions.ExternalFiles"/>). They are not listed in
/// <see cref="Files"/>.
/// </para>
/// <para>
/// The link list (<c>LINKLIST.XML</c>) is <see cref="LinkList"/>, not one of <see cref="Files"/>.
/// </para>
/// <para>
/// A set is saved as a folder or a zip archive with <c>TASKDATA.XML</c> at its root, next to the other files, or as
/// a single XML file without them, into which the elements of external files are merged. Saving to the folder, XML file or zip file the set was loaded from updates it
/// instead, keeping its layout and every file that is not part of the set; <see cref="SaveAsync(SaveOptions?, System.Threading.CancellationToken)"/>
/// saves there without a path.
/// </para>
/// <para>
/// XML comments and processing instructions are not data: loading ignores them, and saving does not write them back.
/// </para>
/// <para>
/// A set is not thread-safe: do not use one set from several threads at the same time.
/// </para>
/// </remarks>
public sealed partial class TaskDataSet
{
    private const string TaskDataFileName = "TASKDATA.XML";

    private readonly List<SetFile> _files;

    /// <summary>
    /// The names of files that were loaded with the set and removed from it since; saving back to the own source deletes
    /// them there.
    /// </summary>
    private readonly List<string> _removed = [];
    private readonly long _maxSetSize;
    /// <summary>Where the other files are read from: the source, or memory after <see cref="LoadOptions.Detach"/>.</summary>
    private readonly ITaskDataSource? _source;

    /// <summary>The source the set was loaded from, also after <see cref="LoadOptions.Detach"/>.</summary>
    private readonly ITaskDataSource? _origin;

    /// <summary>
    /// The canonical full path of the folder that holds TASKDATA.XML, or of the zip file, if the set was loaded
    /// from one; saving there updates the source instead of replacing it.
    /// </summary>
    private readonly string? _originLocation;

    /// <summary>The path of TASKDATA.XML in <see cref="_origin"/>.</summary>
    private readonly string? _taskDataOriginPath;

    /// <summary>Whether the set was loaded from a caller's stream, which saving back does not write to.</summary>
    private bool _loadedFromStream;

    /// <summary>
    /// The errors about XML files whose invalid UTF-8 was replaced by U+FFFD when loading. Saving makes the
    /// loss permanent, so every save reports them again.
    /// </summary>
    private readonly List<Diagnostics.Diagnostic> _replacedText = [];

    /// <summary>Creates an empty set.</summary>
    /// <param name="version">The version of the format.</param>
    /// <param name="dataTransferOrigin">
    /// Which kind of system creates the set (<see cref="IsoTaskData.DataTransferOrigin"/>).
    /// </param>
    public TaskDataSet(IsoVersion version, IsoDataTransferOrigin dataTransferOrigin)
    {
        TaskData = new IsoTaskData
        {
            VersionMajor = version,
            VersionMinor = 3,
            DataTransferOrigin = dataTransferOrigin,
        };
        _files = [];
        _maxSetSize = LoadOptions.Default.MaxSetSize;
        _placement = new ExternalFilePlacement(TaskData);
        Files = new TaskDataSetFiles(this);
    }

    private TaskDataSet(
        IsoTaskData taskData,
        ITaskDataSource source,
        ITaskDataSource origin,
        string taskDataOriginPath,
        List<SetFile> files,
        long maxSetSize,
        ExternalFilePlacement placement)
    {
        TaskData = taskData;
        _placement = placement;
        _source = source;
        _origin = origin;
        _taskDataOriginPath = taskDataOriginPath;
        _originLocation = origin switch
        {
            DirectoryTaskDataSource folder => StoragePaths.Canonical(
                Path.Combine(folder.RootPath, FolderOf(taskDataOriginPath).Replace('/', Path.DirectorySeparatorChar))),
            ZipTaskDataSource { FilePath: { } zip } => StoragePaths.Canonical(zip),
            _ => null,
        };
        _files = files;
        _maxSetSize = maxSetSize;
        Files = new TaskDataSetFiles(this);
        foreach (var reference in FileReferencesOf(taskData).Where(r => r.Element is IsoGrid or IsoPoint))
        {
            RememberOwnFile(reference.Element, reference.FileName);
        }
    }

    /// <summary>The content of <c>TASKDATA.XML</c>.</summary>
    public IsoTaskData TaskData { get; }

    /// <summary>The other files of the set, such as TimeLogs and grids: to list, read, add, replace and remove them.</summary>
    public TaskDataSetFiles Files { get; }

    /// <summary>
    /// Whether an element is part of the set: it is <see cref="TaskData"/> or <see cref="LinkList"/>, or leads up to one
    /// of them through <see cref="IsoElement.Parent"/>; e.g. after an app undoes a change or after a conversion,
    /// <c>if (!set.Contains(partfield)) { /* it was removed */ }</c>.
    /// </summary>
    /// <remarks>
    /// An element removed from its list, or one inside it, is no longer part of the set, nor is one not yet added, nor
    /// are the elements a conversion removed (<see cref="Diagnostics.IsoXmlDiagnostics.RemovedByConversion"/>), nor is a
    /// link list once <see cref="LinkList"/> is set to another one or to <see langword="null"/>.
    /// </remarks>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> if the element is part of the set.</returns>
    public bool Contains(IsoElement element)
    {
        Guard.NotNull(element);
        var root = element;
        while (root.Parent is { } parent)
        {
            root = parent;
        }

        return ReferenceEquals(root, TaskData) || ReferenceEquals(root, LinkList);
    }
}
