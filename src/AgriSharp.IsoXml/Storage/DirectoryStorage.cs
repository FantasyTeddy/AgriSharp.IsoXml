using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Storage;

/// <summary>
/// Reads a task data set from a folder. Files are opened when they are needed. The folder can also be updated in
/// place (<see cref="IUpdatableTaskDataSource"/>), which is how a set is saved back to the folder it was loaded from.
/// </summary>
public sealed class DirectoryTaskDataSource : IUpdatableTaskDataSource
{
    /// <summary>Creates a source for the folder <paramref name="path"/>.</summary>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public DirectoryTaskDataSource(string path)
    {
        Guard.NotNull(path);
        RootPath = Path.GetFullPath(path);
        if (!Directory.Exists(RootPath))
        {
            throw new DirectoryNotFoundException($"The folder '{RootPath}' does not exist.");
        }
    }

    /// <summary>The full path of the folder.</summary>
    public string RootPath { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// New files are written under temporary names and renamed into place on commit, any <c>TASKDATA.XML</c> last;
    /// deleted files are removed after that. If the folder was deleted, it is created again.
    /// </remarks>
    public ValueTask<ITaskDataUpdate> BeginUpdateAsync(CancellationToken cancellationToken = default) =>
        new(new DirectoryTaskDataUpdate(RootPath));

    /// <inheritdoc/>
    /// <remarks>
    /// Subfolders that cannot be read (e.g. <c>System Volume Information</c> on a USB stick) and links to other
    /// folders are skipped, the same on every runtime. The folder itself must be readable.
    /// </remarks>
    public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default)
    {
        var files = new List<TaskDataFile>();
        var root = new DirectoryInfo(RootPath);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var folder = pending.Pop();
            var isRoot = ReferenceEquals(folder, root);
            List<FileInfo> folderFiles;
            List<DirectoryInfo> subfolders;
            try
            {
                // Sorted, so that the set lists its files in the same order on every file system.
                folderFiles = [.. folder.EnumerateFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Name, StringComparer.Ordinal)];
                subfolders = [.. folder.EnumerateDirectories()
                    .Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0)
                    .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.Name, StringComparer.Ordinal)
                    .Reverse()];
            }
            catch (Exception ex) when (!isRoot && ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                continue;
            }

            foreach (var file in folderFiles)
            {
                var relative = file.FullName.Substring(RootPath.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                // No length: files in a folder may change while the set is used, e.g. a TimeLog that is still written.
                files.Add(new TaskDataFile(relative.Replace(Path.DirectorySeparatorChar, '/'), null));
            }

            foreach (var subfolder in subfolders)
            {
                pending.Push(subfolder);
            }
        }

        return new ValueTask<IReadOnlyList<TaskDataFile>>(files);
    }

    /// <inheritdoc/>
    public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(path);
        var fullPath = StoragePaths.Resolve(RootPath, path);
        // Other programs may still write the file (e.g. a TimeLog that is being recorded) or delete it.
        Stream stream = new FileStream(
            fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return new ValueTask<Stream>(stream);
    }
}

/// <summary>
/// Writes a task data set into a folder. A new or empty folder simply receives the files. An existing folder must
/// contain a <c>TASKDATA.XML</c> and needs <c>overwrite</c>; then the task data set in it is replaced, not the folder:
/// the new files are written under temporary names and renamed into place when the write is committed, with
/// <c>TASKDATA.XML</c> last, and afterwards ISOXML files (short names ending in <c>.XML</c> or <c>.BIN</c>) that the
/// new set does not contain are removed. Other files and subfolders are left alone. Nothing happens until the first
/// file is created.
/// </summary>
/// <remarks>
/// Replacing is all-or-nothing up to the final renames: if committing fails halfway, some new files may stand next to
/// the previous <c>TASKDATA.XML</c>. Because <c>TASKDATA.XML</c> is renamed last, the previous set stays readable until then.
/// </remarks>
public sealed class DirectoryTaskDataTarget : ITaskDataTarget
{
    private readonly bool _overwrite;
    private readonly List<(string Temp, string Final)> _written = [];
    private readonly List<(string Name, string Reason)> _notRemoved = [];
    private readonly List<string> _deletions = [];
    private readonly Dictionary<string, HashSet<string>> _existingNames = new(StringComparer.Ordinal);
    private bool _started;
    private bool _createdFolder;
    private bool _finished;

    /// <summary>Creates a target for the folder <paramref name="path"/>.</summary>
    /// <param name="path">The folder that will contain <c>TASKDATA.XML</c>.</param>
    /// <param name="overwrite">
    /// Whether the task data set in an existing folder is replaced. An empty folder needs no permission; a folder
    /// with content is only used if it contains a <c>TASKDATA.XML</c>, so that a wrong path cannot touch unrelated files.
    /// </param>
    public DirectoryTaskDataTarget(string path, bool overwrite = false)
        : this(path, overwrite, updateInPlace: false)
    {
    }

    /// <summary>Creates a target that updates the folder a set was loaded from (<paramref name="updateInPlace"/>).</summary>
    internal DirectoryTaskDataTarget(string path, bool overwrite, bool updateInPlace)
    {
        Guard.NotNull(path);
        TargetPath = StoragePaths.Canonical(path);
        _overwrite = overwrite;
        UpdateInPlace = updateInPlace;
    }

    /// <summary>The full path of the target folder.</summary>
    public string TargetPath { get; }

    internal bool Overwrite => _overwrite;

    /// <summary>
    /// Set when a set is saved over the folder it was loaded from: the folder is updated, not replaced. Only the files
    /// the update asks to delete are removed (other files there are unavailable files of the set or were written by
    /// others since loading), and the folder needs no <c>TASKDATA.XML</c>, which may have been deleted since.
    /// </summary>
    internal bool UpdateInPlace { get; }

    /// <summary>Files that could not be removed when committing (stale files, or deletions of an update), with the reason.</summary>
    internal IReadOnlyList<(string Name, string Reason)> NotRemoved => _notRemoved;

    /// <inheritdoc/>
    /// <exception cref="IOException">The folder exists and may not be used.</exception>
    public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(path);
        Start();
        var final = FinalPathFor(StoragePaths.Resolve(TargetPath, path));
        Directory.CreateDirectory(Path.GetDirectoryName(final)!);
        var temp = Path.Combine(Path.GetDirectoryName(final)!, StoragePaths.TempName(Path.GetFileName(final)));
        Stream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        _written.Add((temp, final));
        return new ValueTask<Stream>(stream);
    }

    /// <inheritdoc/>
    public ValueTask CommitAsync(CancellationToken cancellationToken = default)
    {
        Start();
        cancellationToken.ThrowIfCancellationRequested();

        // TASKDATA.XML last, so that the previous set stays readable until the new one is complete; otherwise in the
        // order of creation (an update creates its XML file last).
        var ordered = _written.OrderBy(w => IsTaskData(w.Final) ? 1 : 0).ToList();
        foreach (var (temp, final) in ordered)
        {
            try
            {
                // Replacing was allowed for the whole folder when the target started.
                StoragePaths.MoveIntoPlace(temp, final, replace: true);
            }
            catch (NewContentKeptException)
            {
                _ = _written.Remove((temp, final));
                throw;
            }
        }

        _finished = true;
        if (UpdateInPlace)
        {
            DeleteRequested();
        }
        else
        {
            RemoveStale();
        }

        return default;
    }

    /// <summary>Discards the written files unless the target was committed.</summary>
    public ValueTask DisposeAsync()
    {
        if (!_finished)
        {
            _finished = true;
            foreach (var (temp, _) in _written)
            {
                TryDelete(() => File.Delete(temp));
            }

            if (_createdFolder && Directory.Exists(TargetPath) && !Directory.EnumerateFileSystemEntries(TargetPath).Any())
            {
                TryDelete(() => Directory.Delete(TargetPath));
            }
        }

        return default;
    }

    /// <summary>
    /// Throws if an existing folder may not be used: an empty folder always may; otherwise only with
    /// <paramref name="overwrite"/>, and only if it contains a <c>TASKDATA.XML</c>.
    /// </summary>
    internal static void CheckUsable(string folder, bool overwrite, bool requireTaskData = true)
    {
        // Temporary files of an earlier save that did not finish do not count.
        if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).All(e => StoragePaths.IsTempName(Path.GetFileName(e))))
        {
            return;
        }

        if (!overwrite)
        {
            throw new IOException($"The folder '{folder}' already exists. Set SaveOptions.Overwrite (or pass overwrite: true to the target) to replace the task data in it.");
        }

        if (requireTaskData && !Directory.EnumerateFiles(folder).Any(f => IsTaskData(f)))
        {
            throw new IOException(
                $"The folder '{folder}' is not used, because it is not empty and contains no TASKDATA.XML. "
                + "Save to an empty or new folder, or to a folder that holds a task data set.");
        }
    }

    private static bool IsTaskData(string path) => string.Equals(Path.GetFileName(path), "TASKDATA.XML", StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary file is ignored when sets are loaded.
        }
    }

    /// <summary>Requests that a file is deleted when an update is committed.</summary>
    internal void AddDeletion(string path)
    {
        Guard.NotNull(path);
        Start();
        _deletions.Add(FinalPathFor(StoragePaths.Resolve(TargetPath, path)));
    }

    /// <summary>
    /// The path a file is written to: an existing file whose name differs only in case is replaced under its own
    /// name, so that no second file appears on a case-sensitive file system.
    /// </summary>
    private string FinalPathFor(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        if (!_existingNames.TryGetValue(folder, out var names))
        {
            names = Directory.Exists(folder)
                ? new HashSet<string>(Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)!), StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            _existingNames[folder] = names;
        }

        var name = Path.GetFileName(path);
        if (names.Contains(name))
        {
            return path;
        }

        var variant = names.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        return variant is null ? path : Path.Combine(folder, variant);
    }

    /// <summary>Deletes the files an update asked to delete, unless the update also wrote them.</summary>
    private void DeleteRequested()
    {
        var written = new HashSet<string>(_written.Select(w => w.Final), StringComparer.Ordinal);
        foreach (var file in _deletions.Where(d => !written.Contains(d) && File.Exists(d)))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _notRemoved.Add((Path.GetFileName(file), ex.Message));
            }
        }
    }

    /// <summary>Removes ISOXML files directly in the folder that the new set does not contain.</summary>
    private void RemoveStale()
    {
        var written = new HashSet<string>(
            _written.Where(w => Path.GetDirectoryName(w.Final) == TargetPath).Select(w => Path.GetFileName(w.Final)),
            StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(TargetPath).ToList())
        {
            var name = Path.GetFileName(file);
            if (StoragePaths.IsIsoXmlFileName(name) && !written.Contains(name))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _notRemoved.Add((name, ex.Message));
                }
            }
        }
    }

    private void Start()
    {
        if (_finished)
        {
            throw new InvalidOperationException("The target has already been committed or disposed.");
        }

        if (_started)
        {
            return;
        }

        if (File.Exists(TargetPath))
        {
            throw new IOException($"'{TargetPath}' is a file, not a folder.");
        }

        CheckUsable(TargetPath, _overwrite, requireTaskData: !UpdateInPlace);
        _createdFolder = !Directory.Exists(TargetPath);
        Directory.CreateDirectory(TargetPath);
        _started = true;
    }
}

/// <summary>An update of a folder in place, built on the folder target in update mode.</summary>
internal sealed class DirectoryTaskDataUpdate(string root) : ITaskDataUpdate
{
    private readonly DirectoryTaskDataTarget _target = new(root, overwrite: true, updateInPlace: true);

    /// <summary>Files that could not be deleted when committing, with the reason.</summary>
    public IReadOnlyList<(string Name, string Reason)> NotRemoved => _target.NotRemoved;

    public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default) => _target.CreateAsync(path, cancellationToken);

    public ValueTask DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        _target.AddDeletion(path);
        return default;
    }

    public ValueTask CommitAsync(CancellationToken cancellationToken = default) => _target.CommitAsync(cancellationToken);

    public ValueTask DisposeAsync() => _target.DisposeAsync();
}

/// <summary>Maps relative storage paths to file system paths, and names temporary files.</summary>
internal static class StoragePaths
{
    private static readonly Regex IsoXmlFileNamePattern = new(
        "^[A-Za-z0-9_-]{1,8}\\.(XML|BIN)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly char[] ForbiddenNameChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static readonly Regex DeviceNamePattern = new(
        "^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TempNamePattern = new(
        "^\\..*\\.tmp-[0-9a-f]{32}(\\.old)?$", RegexOptions.CultureInvariant);

    /// <summary>Combines a root and a relative path and rejects paths that leave the root.</summary>
    public static string Resolve(string root, string relativePath)
    {
        var combined = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? root : root + Path.DirectorySeparatorChar;
        var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!combined.StartsWith(prefix, comparison))
        {
            throw new ArgumentException($"The path '{relativePath}' leaves the root folder.", nameof(relativePath));
        }

        return combined;
    }

    /// <summary>
    /// The full path without a trailing separator (except for a root such as <c>C:\</c>), so that two spellings
    /// of the same folder compare equal.
    /// </summary>
    public static string Canonical(string path)
    {
        if (Path.DirectorySeparatorChar == '\\')
        {
            // Long-path prefixes name the same file: \\?\C:\x is C:\x, \\?\UNC\server\share is \\server\share.
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                path = @"\\" + path.Remove(0, 8);
            }
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            {
                path = path.Substring(4);
            }
        }

        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed.Length < root.Length ? root : trimmed;
    }

    /// <summary>
    /// Moves a finished temporary file to <paramref name="destination"/>. An existing file is replaced only if
    /// <paramref name="replace"/> is set; otherwise, also if a file appeared there during the save, an
    /// <see cref="IOException"/> is thrown.
    /// </summary>
    /// <exception cref="NewContentKeptException">
    /// Replacing failed after the old file was moved away; the new content is kept in <paramref name="temp"/>, which the
    /// caller must not delete.
    /// </exception>
    public static void MoveIntoPlace(string temp, string destination, bool replace)
    {
        if (replace && File.Exists(destination))
        {
            try
            {
                File.Replace(temp, destination, destinationBackupFileName: null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && !File.Exists(destination))
            {
                throw new NewContentKeptException($"Replacing '{destination}' failed; the new content is in '{temp}'.", ex);
            }

            return;
        }

        try
        {
            File.Move(temp, destination);
        }
        catch (IOException ex) when (File.Exists(destination))
        {
            throw new IOException(
                replace
                    ? $"The file '{destination}' appeared while saving; save again to replace it."
                    : $"The file '{destination}' already exists. Set SaveOptions.Overwrite (or pass overwrite: true to the target) to replace it.",
                ex);
        }
    }

    /// <summary>Normalizes a path inside an archive: forward slashes, no leading slash.</summary>
    public static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');

    /// <summary>The name of a temporary file or folder next to <paramref name="targetName"/>.</summary>
    public static string TempName(string targetName) => "." + targetName + ".tmp-" + Guid.NewGuid().ToString("N");

    /// <summary>Whether a file or folder name is that of a temporary file or folder of an unfinished or failed save.</summary>
    public static bool IsTempName(string name) => TempNamePattern.IsMatch(name);

    /// <summary>
    /// Whether two existing folders are the same folder reached by different paths (differing in case, or through a
    /// link or another drive mapping): an empty probe file created in one is looked for in the other.
    /// </summary>
    public static bool IsSameFolder(string first, string second) =>
        Directory.Exists(first) && Directory.Exists(second) && WithProbe(first, name => File.Exists(Path.Combine(second, name)));

    /// <summary>
    /// Whether two paths name the same existing file, reached through the same folder by different paths (see
    /// <see cref="IsSameFolder"/>) and a name that is equal, or differs only in case in a folder that ignores case.
    /// A link to a file under another name is not recognised.
    /// </summary>
    public static bool IsSameFile(string first, string second)
    {
        if (string.Equals(first, second, StringComparison.Ordinal))
        {
            return true;
        }

        var (firstFolder, firstName) = (Path.GetDirectoryName(first)!, Path.GetFileName(first));
        var (secondFolder, secondName) = (Path.GetDirectoryName(second)!, Path.GetFileName(second));
        if (!File.Exists(first) || !File.Exists(second) || !string.Equals(firstName, secondName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(firstFolder, secondFolder, StringComparison.Ordinal) && !IsSameFolder(firstFolder, secondFolder))
        {
            return false;
        }

        // On a case-insensitive folder, a probe file is found under its name in upper case.
        return string.Equals(firstName, secondName, StringComparison.Ordinal)
            || WithProbe(firstFolder, name => File.Exists(Path.Combine(firstFolder, name.ToUpperInvariant())));
    }

    /// <summary>Creates an empty probe file with a temporary name in <paramref name="folder"/>, checks it, and deletes it.</summary>
    private static bool WithProbe(string folder, Func<string, bool> check)
    {
        var name = TempName("probe");
        var probe = Path.Combine(folder, name);
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
            }

            return check(name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not writable: the save will fail there anyway.
            return false;
        }
        finally
        {
            try
            {
                File.Delete(probe);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A leftover probe has a temporary name and is ignored when sets are loaded or saved.
            }
        }
    }

    /// <summary>Whether a path lies in a temporary folder of an unfinished or failed save.</summary>
    public static bool IsInTempFolder(string path) => path.Split('/').Any(segment => TempNamePattern.IsMatch(segment));

    /// <summary>
    /// Why a file name cannot be written as a file on every system, or <see langword="null"/> if it can: control
    /// characters, <c>&lt;&gt;:"/\|?*</c>, the names <c>.</c> and <c>..</c>, a trailing dot or space, and the
    /// Windows device names such as <c>CON</c> or <c>NUL</c>.
    /// </summary>
    public static string? UnportableReason(string fileName)
    {
        if (fileName.Length == 0 || fileName is "." or "..")
        {
            return "The name is not a file name.";
        }

        if (fileName.Any(c => c < ' ' || Array.IndexOf(ForbiddenNameChars, c) >= 0))
        {
            return "The name contains a character that is not allowed in file names.";
        }

        if (fileName[fileName.Length - 1] is '.' or ' ')
        {
            return "The name ends with a dot or space, which Windows removes.";
        }

        var stem = fileName.Split('.')[0].TrimEnd(' ');
        return DeviceNamePattern.IsMatch(stem) ? "The name is a reserved device name on Windows." : null;
    }

    /// <summary>Whether a file name looks like a file of a task data set: a short name ending in .XML or .BIN.</summary>
    public static bool IsIsoXmlFileName(string fileName) => IsoXmlFileNamePattern.IsMatch(fileName);
}

/// <summary>Replacing a file failed after the old file was moved away; the new content is kept in a temporary file.</summary>
internal sealed class NewContentKeptException(string message, Exception innerException) : IOException(message, innerException);
