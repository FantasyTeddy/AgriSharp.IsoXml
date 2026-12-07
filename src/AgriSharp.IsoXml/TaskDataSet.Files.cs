using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>The files of the set that <see cref="Files"/> lists, in the order they were loaded or added.</summary>
    internal IReadOnlyList<SetFile> SetFiles => _files.Where(f => !f.IsHidden).ToList();

    /// <summary>
    /// Finds another file of the set by name, ignoring case, as file names in task data are matched; also the link list's,
    /// which <see cref="Files"/> does not list.
    /// </summary>
    internal SetFile? FindFile(string name) =>
        _files.FirstOrDefault(f => string.Equals(f.RelativePath, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds a file that <see cref="Files"/> lists by name, ignoring case.</summary>
    internal SetFile? FindListedFile(string name) => FindFile(name) is { IsHidden: false } file ? file : null;

    /// <summary>
    /// The public description of a file as it is now. A file read from a folder declares no size, as it may still grow,
    /// so its current size on disk is given.
    /// </summary>
    internal TaskDataSetFile Describe(SetFile file)
    {
        var length = file.Length;
        if (length is null && !file.IsChanged && file.IsAvailable && _source is DirectoryTaskDataSource folder)
        {
            var info = new FileInfo(StoragePaths.Resolve(folder.RootPath, file.SourcePath));
            length = info.Exists ? info.Length : null;
        }

        return new TaskDataSetFile(file.RelativePath, length, file.UnavailableReason);
    }

    /// <summary>Removes a file; one that was loaded with the set is deleted when the set is saved back to its source.</summary>
    internal bool RemoveFile(string name)
    {
        var file = FindListedFile(name);
        if (file is null)
        {
            return false;
        }

        _ = _files.Remove(file);
        if (file.FromOrigin)
        {
            _removed.Add(file.RelativePath);
        }

        return true;
    }

    /// <summary>
    /// Adds a file, or gives an existing one (matched ignoring case, also one removed since loading) new content under
    /// its existing name.
    /// </summary>
    internal void SetFileContent(string name, Action<SetFile> setContent)
    {
        var file = FindFile(name);
        if (file is null)
        {
            var removed = _removed.FindIndex(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
            if (removed >= 0)
            {
                file = new SetFile(_removed[removed], fromOrigin: true);
                _removed.RemoveAt(removed);
            }
            else
            {
                file = new SetFile(name, fromOrigin: false);
            }

            _files.Add(file);
        }

        setContent(file);
    }

    /// <summary>
    /// Records that the set was saved to the source it was loaded from: every file is there now, so a later removal
    /// deletes it there, and the removed files are gone (except those whose deletion failed, which a later save
    /// tries again).
    /// </summary>
    private void MarkSavedToOrigin(IReadOnlyCollection<string> notRemoved, SavePlan plan)
    {
        var readsFromOrigin = ReferenceEquals(_source, _origin);
        foreach (var file in _files)
        {
            file.MarkSavedToOrigin(readsFromOrigin ? OriginPathOf(file) : null);
        }

        _ = _removed.RemoveAll(name => !notRemoved.Contains(name, StringComparer.OrdinalIgnoreCase));

        // External files written there are there now; those left out were deleted there, unless that failed.
        foreach (var (file, _) in plan.ExternalFiles)
        {
            file.OriginName = file.FileName;
        }

        foreach (var file in plan.Dropped.Where(f => !notRemoved.Contains(f.FileName, StringComparer.OrdinalIgnoreCase)))
        {
            file.OriginName = null;
            _ = _placement.Removed.Remove(file);
        }
    }

    /// <summary>Throws if <paramref name="name"/> cannot be the name of another file of the set.</summary>
    internal void CheckFileName(string name, string paramName)
    {
        if (FileNameProblem(name) is { } problem)
        {
            throw new ArgumentException(problem, paramName);
        }
    }

    /// <summary>Why <paramref name="name"/> cannot be the name of another file of the set, or <see langword="null"/> if it can.</summary>
    internal string? FileNameProblem(string name)
    {
        if (StoragePaths.UnportableReason(name) is { } reason)
        {
            return $"'{name}' cannot be the name of a file of the set. {reason}";
        }

        if (IsTaskDataName(name)
            || (_taskDataOriginPath is not null && string.Equals(name, FileNameOf(_taskDataOriginPath), StringComparison.OrdinalIgnoreCase)))
        {
            return $"'{name}' is the name of the set's XML file, which is written from TaskData.";
        }

        if (NotNextToSetProblem(name) is { } notInSet)
        {
            return notInSet;
        }

        if (IsLinkListName(name))
        {
            return $"'{name}' is the name of the link list, which is written from TaskDataSet.LinkList.";
        }

        if (IsExternalFileName(name))
        {
            return $"'{name}' is the name of an external file of the set, which is written from TaskData (see TaskDataSet.ExternalFiles).";
        }

        return StoragePaths.IsTempName(name) ? $"'{name}' is a name reserved for temporary files of a save." : null;
    }

    /// <summary>Reads a stream into memory for a file of the set, within <see cref="LoadOptions.MaxSetSize"/>.</summary>
    internal async Task<ArraySegment<byte>> ReadIntoMemoryAsync(string name, Stream content, CancellationToken cancellationToken)
    {
        var (max, maxName) = CountingReadStream.InMemoryLimit(_maxSetSize, "LoadOptions.MaxSetSize");
        var counted = new CountingReadStream(new NonDisposingStream(content), name, declaredLength: null, max, maxName, budget: null);
        try
        {
            var expected = content.CanSeek ? Math.Max(0, content.Length - content.Position) : 0;
            return await ReadAllAsync(counted, expected, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await counted.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Opens the content of a file for reading.</summary>
    /// <param name="file">The file.</param>
    /// <param name="session">The read session of the operation, for a file read from the source; or <see langword="null"/> to open it directly.</param>
    /// <param name="budget">The size budget of the operation, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task<Stream> OpenContentAsync(SetFile file, IReadSession? session, SizeBudget? budget, CancellationToken cancellationToken)
    {
        if (file.Content is { } content)
        {
            return new MemoryStream(content.Array!, content.Offset, content.Count, writable: false);
        }

        if (file.ExternalPath is { } path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
        }

        if (!file.IsAvailable)
        {
            throw new InvalidOperationException($"The file '{file.RelativePath}' is not available: {file.UnavailableReason}");
        }

        var input = session is null
            ? await _source!.OpenReadAsync(file.SourcePath, cancellationToken).ConfigureAwait(false)
            : await session.OpenReadAsync(file.SourcePath, cancellationToken).ConfigureAwait(false);
        return new CountingReadStream(input, file.SourcePath, file.DeclaredLength, long.MaxValue, "LoadOptions.MaxSetSize", budget);
    }
}

/// <summary>A file of a set other than <c>TASKDATA.XML</c>.</summary>
internal sealed class SetFile
{
    /// <summary>A file loaded with the set, read from the source.</summary>
    public SetFile(string relativePath, string sourcePath, long? declaredLength)
    {
        RelativePath = relativePath;
        SourcePath = sourcePath;
        DeclaredLength = declaredLength;
        FromOrigin = true;
    }

    /// <summary>A file whose content is given later, with <see cref="Replace"/> or <see cref="ReplaceWithFile"/>.</summary>
    public SetFile(string relativePath, bool fromOrigin)
    {
        RelativePath = relativePath;
        SourcePath = string.Empty;
        FromOrigin = fromOrigin;
    }

    /// <summary>The path relative to the folder of <c>TASKDATA.XML</c>, as it is saved.</summary>
    public string RelativePath { get; }

    /// <summary>
    /// Whether the file was loaded with the set, so that the source it was loaded from holds a file of this name
    /// (unless it was deleted there since).
    /// </summary>
    public bool FromOrigin { get; private set; }

    /// <summary>The path in the set's current source, for a file that has not been given new content.</summary>
    public string SourcePath { get; set; }

    /// <summary>The length the source declares, checked whenever the file is read; <see langword="null"/> if unknown.</summary>
    public long? DeclaredLength { get; set; }

    /// <summary>Whether <see cref="TaskDataSet.Files"/> does not list the file: the link list's.</summary>
    public bool IsHidden { get; set; }

    /// <summary>The content given in memory, if any.</summary>
    public ArraySegment<byte>? Content { get; private set; }

    /// <summary>The full path of a file on disk that holds the content, read when it is needed, if any.</summary>
    public string? ExternalPath { get; private set; }

    /// <summary>Whether the content is held by the set (in memory or in a file on disk) rather than read from the source.</summary>
    public bool IsChanged => Content is not null || ExternalPath is not null;

    /// <summary>Whether the file was given new content that the source the set was loaded from does not have yet.</summary>
    public bool PendingWrite { get; private set; }

    /// <summary>Why the file cannot be used, or <see langword="null"/> if it is available.</summary>
    public string? UnavailableReason { get; private set; }

    public bool IsAvailable => UnavailableReason is null;

    /// <summary>The size in bytes, or <see langword="null"/> if it is not known before reading the file.</summary>
    public long? Length
    {
        get
        {
            if (Content is { } content)
            {
                return content.Count;
            }

            if (ExternalPath is { } path)
            {
                var info = new FileInfo(path);
                return info.Exists ? info.Length : null;
            }

            return DeclaredLength;
        }
    }



    public void MarkUnavailable(string reason) => UnavailableReason = reason;

    public void Replace(ArraySegment<byte> content)
    {
        Content = content;
        ExternalPath = null;
        UnavailableReason = null;
        PendingWrite = true;
    }

    public void ReplaceWithFile(string fullPath)
    {
        ExternalPath = fullPath;
        Content = null;
        UnavailableReason = null;
        PendingWrite = true;
    }

    /// <summary>
    /// Records that the file was saved to the source the set was loaded from. If the set reads its files from there,
    /// it reads this one from there too from now on, at <paramref name="sourcePath"/>.
    /// </summary>
    public void MarkSavedToOrigin(string? sourcePath)
    {
        FromOrigin = true;
        PendingWrite = false;
        if (sourcePath is not null && IsChanged)
        {
            DeclaredLength = Content?.Count;
            SourcePath = sourcePath;
            Content = null;
            ExternalPath = null;
        }
    }
}
