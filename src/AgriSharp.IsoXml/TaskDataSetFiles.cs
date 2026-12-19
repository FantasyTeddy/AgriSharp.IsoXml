using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml;

/// <summary>
/// The files of a task data set other than <c>TASKDATA.XML</c>, such as TimeLogs and grids. They lie next to
/// <c>TASKDATA.XML</c>; names are matched ignoring case, as task data references them.
/// </summary>
/// <remarks>
/// <para>
/// Changes take effect when the set is saved. Saving the set back to where it was loaded from deletes the removed files
/// there; a folder, or another source that can be updated (<see cref="Storage.IUpdatableTaskDataSource"/>), gets only
/// the added and replaced files, while a zip file is rewritten. A file that is removed is no longer part of the set, so
/// it is not reported as left out. References to files in <see cref="TaskDataSet.TaskData"/> are not changed.
/// </para>
/// <para>
/// Files loaded with the set are read from its source when they are needed, unless the set was loaded with
/// <see cref="LoadOptions.Detach"/>.
/// </para>
/// </remarks>
#pragma warning disable CA1710 // Named after TaskDataSet.Files; a domain object rather than a general collection.
public sealed class TaskDataSetFiles : IReadOnlyCollection<TaskDataSetFile>
#pragma warning restore CA1710
{
    private readonly TaskDataSet _set;

    internal TaskDataSetFiles(TaskDataSet set) => _set = set;

    /// <summary>The number of files.</summary>
    public int Count => _set.SetFiles.Count;

    /// <summary>Whether the set has a file of this name, ignoring case.</summary>
    public bool Contains(string name)
    {
        Guard.NotNull(name);
        return _set.FindListedFile(name) is not null;
    }

    /// <summary>Finds a file by name, ignoring case.</summary>
    /// <returns>The file, or <see langword="null"/> if the set has no file of this name.</returns>
    public TaskDataSetFile? Find(string name)
    {
        Guard.NotNull(name);
        return _set.FindListedFile(name) is { } file ? _set.Describe(file) : null;
    }

    /// <summary>Opens a file for reading. The caller disposes the stream.</summary>
    /// <remarks>
    /// A file of a set loaded from a zip archive is read from the archive, which is opened for each call. Reading many
    /// files of a large archive one by one is therefore slow; load with <see cref="LoadOptions.Detach"/> for that.
    /// </remarks>
    /// <exception cref="FileNotFoundException">
    /// The set has no file of this name, or the file on disk that holds its content (see <see cref="SetFromFile"/>) or
    /// the file in the source is gone.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be read.</exception>
    /// <exception cref="InvalidOperationException">
    /// The file is not available (see <see cref="TaskDataSetFile.UnavailableReason"/>), or the set was loaded from a
    /// stream that has been closed since.
    /// </exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="IsoXmlFormatException">Reading the stream fails if the file turns out to be damaged.</exception>
    public Task<Stream> OpenReadAsync(string name, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(name);
        var file = _set.FindListedFile(name) ?? throw new FileNotFoundException($"The set has no file '{name}'.", name);
        return _set.OpenContentAsync(file, session: null, budget: null, cancellationToken);
    }

    /// <summary>
    /// Removes a file from the set. Saving the set back to where it was loaded from deletes it there; it is not
    /// reported as left out. This also removes a file that is not available, which is otherwise kept there.
    /// </summary>
    /// <returns>Whether the set had a file of this name.</returns>
    public bool Remove(string name)
    {
        Guard.NotNull(name);
        return _set.RemoveFile(name);
    }

    /// <summary>
    /// Adds a file with <paramref name="content"/>, or replaces the content of the file of this name (matched ignoring
    /// case; it keeps its existing name). The array is not copied, so do not change it afterwards.
    /// </summary>
    /// <param name="name">
    /// A file name, without a folder: files of a set lie next to <c>TASKDATA.XML</c>. Any name that every file system
    /// accepts can be used, except those of the files the set writes itself (<c>TASKDATA.XML</c> or the XML file it was
    /// loaded from, the link list, its external files), of a file next to a single XML file that is not part of the
    /// set, and the names reserved for a save's temporary files. Task data references files such as
    /// <c>TLG00001.BIN</c>.
    /// </param>
    /// <param name="content">The content.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> cannot be used as the name of a file of the set.</exception>
    public void Set(string name, byte[] content)
    {
        Guard.NotNull(name);
        Guard.NotNull(content);
        _set.CheckFileName(name, nameof(name));
        _set.SetFileContent(name, f => f.Replace(new ArraySegment<byte>(content)));
    }

    /// <summary>
    /// Adds a file with the content of <paramref name="content"/>, read from its current position into memory, or
    /// replaces the content of the file of this name as <see cref="Set(string, byte[])"/> does. The stream stays open.
    /// </summary>
    /// <param name="name">A file name, as for <see cref="Set(string, byte[])"/>.</param>
    /// <param name="content">The stream to read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> cannot be used as the name of a file of the set.</exception>
    /// <exception cref="IsoXmlLimitExceededException">
    /// The content exceeds <see cref="LoadOptions.MaxSetSize"/> or 2 GB, the most that fits in memory; the set is
    /// unchanged. Use <see cref="SetFromFile"/> for larger files.
    /// </exception>
    public async Task SetAsync(string name, Stream content, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(name);
        Guard.NotNull(content);
        _set.CheckFileName(name, nameof(name));
        var bytes = await _set.ReadIntoMemoryAsync(name, content, cancellationToken).ConfigureAwait(false);
        _set.SetFileContent(name, f => f.Replace(bytes));
    }

    /// <summary>
    /// Adds a file whose content is the file at <paramref name="path"/>, or replaces the content of the file of this
    /// name as <see cref="Set(string, byte[])"/> does. The file is not read now, but each time the set is saved or the
    /// file is read, so it must stay in place; once the set is saved back to a source it reads its files from, it reads
    /// the file from there instead.
    /// </summary>
    /// <param name="name">A file name, as for <see cref="Set(string, byte[])"/>.</param>
    /// <param name="path">The path of the file that holds the content.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> cannot be used as the name of a file of the set.</exception>
    /// <exception cref="FileNotFoundException">There is no file at <paramref name="path"/>.</exception>
    public void SetFromFile(string name, string path)
    {
        Guard.NotNull(name);
        Guard.NotNull(path);
        _set.CheckFileName(name, nameof(name));
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"There is no file '{fullPath}'.", fullPath);
        }

        _set.SetFileContent(name, f => f.ReplaceWithFile(fullPath));
    }

    /// <inheritdoc/>
    public IEnumerator<TaskDataSetFile> GetEnumerator() => _set.SetFiles.Select(_set.Describe).ToList().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// A file of a task data set other than <c>TASKDATA.XML</c>, as it was when it was listed or found. Later changes
/// through <see cref="TaskDataSetFiles"/> are not reflected; find the file again to see them.
/// </summary>
public sealed class TaskDataSetFile
{
    internal TaskDataSetFile(string name, long? length, string? unavailableReason)
    {
        Name = name;
        Length = length;
        UnavailableReason = unavailableReason;
    }

    /// <summary>The file name, as it is saved next to <c>TASKDATA.XML</c>.</summary>
    public string Name { get; }

    /// <summary>
    /// The size in bytes, or <see langword="null"/> if it is not known before reading the file. For a file read from a
    /// folder, it is the size on disk when the file was listed or found; the file may still grow.
    /// </summary>
    public long? Length { get; }

    /// <summary>
    /// Whether the file can be used. A file is not available if its name cannot be written on every file system, or if
    /// loading with <see cref="LoadOptions.Detach"/> found it damaged or too large (see <see cref="LoadOptions.MaxSetSize"/>).
    /// Without <c>Detach</c>, a file is read only when it is needed, and a damaged one fails then. Giving the file new
    /// content makes it available again.
    /// </summary>
    public bool IsAvailable => UnavailableReason is null;

    /// <summary>Why the file is not available, or <see langword="null"/> if it is.</summary>
    public string? UnavailableReason { get; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}
