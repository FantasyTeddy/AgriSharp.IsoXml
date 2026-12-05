using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
/// When a single XML file is loaded by its path, only the files it references belong to the set;
/// this version does not resolve references to other files yet.
/// </para>
/// <para>
/// A set is saved as a folder or a zip archive with <c>TASKDATA.XML</c> at its root, next to the other files, or as
/// a single XML file without them. Saving to the folder, XML file or zip file the set was loaded from updates it
/// instead, keeping its layout and every file that is not part of the set.
/// </para>
/// <para>
/// A set is not thread-safe: do not use one set from several threads at the same time.
/// </para>
/// </remarks>
public sealed partial class TaskDataSet
{
    private const string TaskDataFileName = "TASKDATA.XML";

    private readonly List<SetFile> _files;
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
    /// Which kind of system creates the set. It also decides the sign of IDs that are assigned automatically:
    /// positive for farm management software, negative for task controllers.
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
    }

    private TaskDataSet(
        IsoTaskData taskData, ITaskDataSource source, ITaskDataSource origin, string taskDataOriginPath, List<SetFile> files, long maxSetSize)
    {
        TaskData = taskData;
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
    }

    /// <summary>The content of <c>TASKDATA.XML</c>.</summary>
    public IsoTaskData TaskData { get; }

    /// <summary>The paths of the other files, relative to the folder of <c>TASKDATA.XML</c>.</summary>
    internal IReadOnlyList<string> OtherFilePaths => _files.Select(f => f.RelativePath).ToList();

    /// <summary>Finds another file of the set by name, ignoring case, as file names in task data are matched.</summary>
    internal SetFile? FindFile(string relativePath) =>
        _files.FirstOrDefault(f => string.Equals(f.RelativePath, relativePath, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A file of a set other than <c>TASKDATA.XML</c>.</summary>
internal sealed class SetFile(string relativePath, string sourcePath, long? declaredLength)
{
    /// <summary>The path relative to the folder of <c>TASKDATA.XML</c>, as it is saved.</summary>
    public string RelativePath { get; } = relativePath;

    /// <summary>The path in the set's current source.</summary>
    public string SourcePath { get; set; } = sourcePath;

    /// <summary>The length the source declares, checked whenever the file is read; <see langword="null"/> if unknown.</summary>
    public long? DeclaredLength { get; set; } = declaredLength;

    /// <summary>Why the file cannot be used, or <see langword="null"/> if it is available.</summary>
    public string? UnavailableReason { get; private set; }

    public bool IsAvailable => UnavailableReason is null;

    public void MarkUnavailable(string reason) => UnavailableReason = reason;
}
