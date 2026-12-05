using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// Loads a set from a folder, a zip file, or a single XML file. In a folder or archive, the
    /// <c>TASKDATA.XML</c> closest to the root is used, at any depth, together with the files next to it.
    /// A single XML file (a path ending in <c>.xml</c>, usually <c>TASKDATA.XML</c>, but any name is accepted) is the
    /// set's <c>TASKDATA.XML</c> and brings only the files next to it that it references: the TimeLogs, grids and
    /// attached files. Load the folder to include the other files.
    /// </summary>
    /// <exception cref="FileNotFoundException">The path does not exist.</exception>
    /// <exception cref="ArgumentException">The path is a file that is neither a zip file nor an XML file (ending in <c>.xml</c>).</exception>
    /// <exception cref="IsoXmlFormatException">The set cannot be read at all.</exception>
    /// <exception cref="IsoXmlLimitExceededException">The set exceeds a limit set in <see cref="LoadOptions"/>.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Loading reported errors and <see cref="LoadOptions.Strict"/> is set.</exception>
    public static async Task<LoadResult> LoadAsync(string path, LoadOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(path);
        var fullPath = Path.GetFullPath(path);
        if (Directory.Exists(fullPath))
        {
            return await LoadCoreAsync(new DirectoryTaskDataSource(fullPath), null, options, cancellationToken).ConfigureAwait(false);
        }

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"'{fullPath}' does not exist.", fullPath);
        }

        if (await IsZipFileAsync(fullPath, cancellationToken).ConfigureAwait(false))
        {
            return await LoadCoreAsync(new ZipTaskDataSource(fullPath), null, options, cancellationToken).ConfigureAwait(false);
        }

        var name = Path.GetFileName(fullPath);
        if (!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"'{fullPath}' is neither a zip file nor an XML file. Load the folder, a zip file, an XML file or a stream instead.", nameof(path));
        }

        // Only this file and the files it references; the folder is not listed, since it may hold anything.
        // The name as it is on disk, so that saving over it keeps it.
        var folder = Path.GetDirectoryName(fullPath)!;
        name = new DirectoryInfo(folder).EnumerateFiles(name)
            .Select(f => f.Name)
            .FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) ?? name;
        var taskDataFile = new TaskDataFile(name, null);
        return await LoadCoreAsync(new DirectoryTaskDataSource(folder), taskDataFile, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads a set from a stream that contains a zip archive or a single XML file, starting at the stream's
    /// current position. Other streams are read into memory, but a seekable zip stream is read on demand: it
    /// must stay open as long as the set is used, unless <see cref="LoadOptions.Detach"/> is set.
    /// </summary>
    /// <remarks>
    /// The set moves the position of a stream it reads on demand, so do not use the stream otherwise while the set
    /// is in use, and do not load two sets from the same stream. After loading, the stream's position is undefined.
    /// If the stream is closed after loading (e.g. in a <c>using</c> block), load with <see cref="LoadOptions.Detach"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The stream is at its end.</exception>
    /// <exception cref="IsoXmlFormatException">The set cannot be read at all.</exception>
    /// <exception cref="IsoXmlLimitExceededException">The set exceeds a limit set in <see cref="LoadOptions"/>.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Loading reported errors and <see cref="LoadOptions.Strict"/> is set.</exception>
    public static async Task<LoadResult> LoadAsync(Stream stream, LoadOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        options ??= LoadOptions.Default;

        if (!stream.CanSeek)
        {
            var (max, maxName) = CountingReadStream.InMemoryLimit(options.MaxSetSize, "LoadOptions.MaxSetSize");
            ArraySegment<byte> buffered;
            using (var counted = new CountingReadStream(new NonDisposingStream(stream), "stream", null, max, maxName, null))
            {
                buffered = await ReadAllAsync(counted, 0, cancellationToken).ConfigureAwait(false);
            }

            stream = new MemoryStream(buffered.Array!, buffered.Offset, buffered.Count, writable: false);
        }

        if (stream.Position >= stream.Length)
        {
            throw new ArgumentException(
                stream.Position == 0
                    ? "The stream is empty; nothing can be loaded."
                    : $"The stream is at its end (position {stream.Position} of {stream.Length}); nothing can be loaded. Did you forget to set Position = 0?",
                nameof(stream));
        }

        var start = stream.Position;
        var header = new byte[4];
        var read = await ReadAtMostAsync(stream, header, cancellationToken).ConfigureAwait(false);
        stream.Position = start;
        LoadResult result;
        if (read == 4 && IsZipHeader(header))
        {
            result = await LoadCoreAsync(new ZipTaskDataSource(stream), null, options, cancellationToken).ConfigureAwait(false);
            result.TaskDataSet._loadedFromStream = true;
            return result;
        }

        var (xmlMax, xmlMaxName) = CountingReadStream.InMemoryLimit(options.MaxXmlFileSize, "LoadOptions.MaxXmlFileSize");
        ArraySegment<byte> xml;
        using (var counted = new CountingReadStream(new NonDisposingStream(stream), TaskDataFileName, null, xmlMax, xmlMaxName, null))
        {
            xml = await ReadAllAsync(counted, stream.Length - start, cancellationToken).ConfigureAwait(false);
        }

        var store = new MemoryTaskDataStore();
        store.SetFile(TaskDataFileName, xml);
        result = await LoadCoreAsync(store, null, options, cancellationToken).ConfigureAwait(false);
        result.TaskDataSet._loadedFromStream = true;
        return result;
    }

    /// <summary>Loads a set from any source.</summary>
    /// <exception cref="IsoXmlFormatException">The set cannot be read at all.</exception>
    /// <exception cref="IsoXmlLimitExceededException">The set exceeds a limit set in <see cref="LoadOptions"/>.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Loading reported errors and <see cref="LoadOptions.Strict"/> is set.</exception>
    public static Task<LoadResult> LoadAsync(ITaskDataSource source, LoadOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(source);
        return LoadCoreAsync(source, null, options, cancellationToken);
    }

    /// <param name="source">Where the set is read from.</param>
    /// <param name="singleTaskData">An XML file chosen by path, used as TASKDATA.XML; then the source is not listed.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    private static async Task<LoadResult> LoadCoreAsync(
        ITaskDataSource source, TaskDataFile? singleTaskData, LoadOptions? options, CancellationToken cancellationToken)
    {
        options ??= LoadOptions.Default;
        var diagnostics = new List<Diagnostic>();

        TaskDataFile taskDataFile;
        List<SetFile> files;
        List<string>? namesNextTo = null;
        if (singleTaskData is not null)
        {
            // The files it references belong to the set; they are chosen once the XML is read.
            taskDataFile = singleTaskData;
            files = [];
            if (source is DirectoryTaskDataSource folder)
            {
                namesNextTo = Directory.EnumerateFiles(folder.RootPath)
                    .Select(f => Path.GetFileName(f)!)
                    .Where(name => !string.Equals(name, taskDataFile.Path, StringComparison.Ordinal) && !StoragePaths.IsInTempFolder(name))
                    .ToList();
            }
        }
        else
        {
            var listed = await source.ListFilesAsync(cancellationToken).ConfigureAwait(false);
            (taskDataFile, files) = SelectSetFiles(listed, diagnostics);
        }

        var (xmlMax, xmlMaxName) = CountingReadStream.InMemoryLimit(options.MaxXmlFileSize, "LoadOptions.MaxXmlFileSize");
        ArraySegment<byte> bytes;
        var input = await source.OpenReadAsync(taskDataFile.Path, cancellationToken).ConfigureAwait(false);
        using (var counted = new CountingReadStream(input, taskDataFile.Path, taskDataFile.Length, xmlMax, xmlMaxName, null))
        {
            bytes = await ReadAllAsync(counted, Math.Min(taskDataFile.Length ?? 0, xmlMax), cancellationToken).ConfigureAwait(false);
        }

        var decoded = XmlTextDecoder.Decode(bytes, options.Encoding);
        var location = new DiagnosticLocation(taskDataFile.Path);
        if (decoded.NonUtf8EncodingName is { } encodingName)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.NonUtf8Encoding, location, encodingName));
        }

        Diagnostic? replacedText = null;
        if (decoded.InvalidUtf8 is { } invalid)
        {
            if (!decoded.ReadWithFallback)
            {
                replacedText = Diagnostic.Create(IsoXmlDiagnostics.InvalidUtf8, location, taskDataFile.Path, invalid.Count, invalid.FirstOffset);
                diagnostics.Add(replacedText);
            }
            else if (invalid.HasValidMultiByteSequences)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.DamagedUtf8ReadWithEncoding, location, taskDataFile.Path, invalid.FirstOffset, decoded.NonUtf8EncodingName));
            }
        }

        XmlReadResult parsed;
        using (decoded.Reader)
        {
            parsed = TaskDataXml.Parse(decoded.Reader, taskDataFile.Path);
        }

        diagnostics.AddRange(parsed.Diagnostics);

        // References are resolved once for the whole set, so that later all XML files of a set take part.
        ReferenceResolver.Resolve(parsed.Root, diagnostics, taskDataFile.Path);

        if (namesNextTo is not null)
        {
            files = ReferencedFilesNextTo(parsed.Root, namesNextTo);
            var notReferenced = namesNextTo.Count(n => !files.Any(f => string.Equals(f.RelativePath, n, StringComparison.Ordinal)));
            if (notReferenced > 0)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.FilesNextToSingleTaskData, new DiagnosticLocation(taskDataFile.Path), notReferenced, taskDataFile.Path));
            }
        }

        var readFrom = options.Detach
            ? await DetachAsync(source, files, options.MaxSetSize - bytes.Count, diagnostics, cancellationToken).ConfigureAwait(false)
            : source;

        var set = new TaskDataSet(parsed.Root, readFrom, source, taskDataFile.Path, files, options.MaxSetSize);
        if (replacedText is not null)
        {
            set._replacedText.Add(replacedText);
        }

        set.ReportMissingFiles(diagnostics, taskDataFile.Path);
        set.ReportLengthMismatches(diagnostics, taskDataFile.Path);

        var result = new LoadResult(set, diagnostics);
        return options.Strict ? result.ThrowIfErrors() : result;
    }

    /// <summary>
    /// Chooses the TASKDATA.XML closest to the root and the files directly next to it. Subfolders are not part of
    /// the set; files the standard references are always next to TASKDATA.XML.
    /// </summary>
    private static (TaskDataFile TaskData, List<SetFile> Files) SelectSetFiles(IReadOnlyList<TaskDataFile> listed, List<Diagnostic> diagnostics)
    {
        var visible = listed.Where(f => !StoragePaths.IsInTempFolder(f.Path)).ToList();
        var candidates = visible
            .Where(f => IsTaskDataName(FileNameOf(f.Path)))
            .OrderBy(f => Depth(f.Path))
            .ThenBy(f => f.Path, StringComparer.Ordinal)
            .ToList();
        if (candidates.Count == 0)
        {
            throw new IsoXmlFormatException("The source contains no TASKDATA.XML.");
        }

        var taskData = candidates[0];
        if (candidates.Count > 1)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.MultipleTaskDataFiles, new DiagnosticLocation(taskData.Path), candidates.Count, taskData.Path));
        }

        var root = FolderOf(taskData.Path);
        var files = new List<SetFile>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var subfolders = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in visible)
        {
            if (!file.Path.StartsWith(root, StringComparison.Ordinal))
            {
                continue;
            }

            var relative = file.Path.Substring(root.Length);
            var segments = relative.Split('/');
            if (segments.Length > 1)
            {
                subfolders.Add(segments[0]);
            }
            else if (IsTaskDataName(relative))
            {
                continue;
            }
            else if (names.TryGetValue(relative, out var kept))
            {
                // File names in task data are matched ignoring case, and a folder on Windows cannot hold both.
                diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.FileNamesDifferOnlyInCase, new DiagnosticLocation(file.Path), file.Path, root + kept));
            }
            else
            {
                names.Add(relative, relative);
                var setFile = new SetFile(relative, file.Path, file.Length);
                if (StoragePaths.UnportableReason(relative) is { } reason)
                {
                    // Kept in its source (and in a zip saved over it), but never written as a file.
                    setFile.MarkUnavailable(reason);
                    diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.FileUnavailable, new DiagnosticLocation(file.Path), relative, reason));
                }

                files.Add(setFile);
            }
        }

        foreach (var subfolder in subfolders)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.SubfolderNotPartOfSet, new DiagnosticLocation(root + subfolder), root + subfolder));
        }

        return (taskData, files);
    }

    /// <summary>
    /// Copies the other files into memory. A file that exceeds the budget, is longer or shorter than it declares,
    /// or cannot be read, is marked unavailable and reported, as a partial failure.
    /// </summary>
    private static async Task<MemoryTaskDataStore> DetachAsync(
        ITaskDataSource source, List<SetFile> files, long budget, List<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var store = new MemoryTaskDataStore();
        var sizeBudget = new SizeBudget(budget, "LoadOptions.MaxSetSize");
        var (max, maxName) = CountingReadStream.InMemoryLimit(long.MaxValue, "LoadOptions.MaxSetSize");
        var session = await Batch.BeginAsync(source, cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var file in files)
            {
                var remainingBefore = sizeBudget.Remaining;
                try
                {
                    var input = await session.OpenReadAsync(file.SourcePath, cancellationToken).ConfigureAwait(false);
                    ArraySegment<byte> content;
                    using (var counted = new CountingReadStream(input, file.SourcePath, file.DeclaredLength, max, maxName, sizeBudget))
                    {
                        content = await ReadAllAsync(counted, Math.Min(file.DeclaredLength ?? 0, sizeBudget.Remaining), cancellationToken).ConfigureAwait(false);
                    }

                    store.SetFile(file.RelativePath, content);
                    file.SourcePath = file.RelativePath;
                    file.DeclaredLength = content.Count;
                }
                catch (Exception ex) when (ex is IsoXmlFormatException or IsoXmlLimitExceededException or IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // The rejected content is discarded, so it does not count against the budget of later files.
                    sizeBudget.Restore(remainingBefore);
                    file.MarkUnavailable(ex.Message);
                    diagnostics.Add(Diagnostic.Create(
                        IsoXmlDiagnostics.FileUnavailable, new DiagnosticLocation(file.RelativePath), file.RelativePath, ex.Message));
                }
            }
        }
        finally
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }

        return store;
    }

    private static async Task<bool> IsZipFileAsync(string path, CancellationToken cancellationToken)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
        try
        {
            var header = new byte[4];
            return await ReadAtMostAsync(file, header, cancellationToken).ConfigureAwait(false) == 4 && IsZipHeader(header);
        }
        finally
        {
            await file.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static async Task<int> ReadAtMostAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadChunkAsync(buffer, read, buffer.Length - read, cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return read;
    }

    /// <summary>A local file header, or the end record that an empty archive consists of.</summary>
    private static bool IsZipHeader(byte[] header) =>
        header[0] == (byte)'P' && header[1] == (byte)'K' && ((header[2] == 3 && header[3] == 4) || (header[2] == 5 && header[3] == 6));

    /// <summary>
    /// Reads a stream to the end into one buffer, sized up front from <paramref name="expectedLength"/> where that
    /// is plausible. Limits are enforced by the <see cref="CountingReadStream"/> the caller wraps around the stream.
    /// </summary>
    private static async Task<ArraySegment<byte>> ReadAllAsync(Stream input, long expectedLength, CancellationToken cancellationToken)
    {
        // Declared lengths are not trusted, so only a moderate amount is reserved up front.
        var capacity = (int)Math.Min(Math.Max(expectedLength, 0), 64L * 1024 * 1024);
        using var buffer = new MemoryStream(capacity);
        var chunk = new byte[81920];
        while (true)
        {
            var n = await input.ReadChunkAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                // The buffer grows by doubling; trim it when much of it would stay unused, since detached files are kept.
                return buffer.Capacity - buffer.Length > Math.Max(buffer.Length / 4, 4096)
                    ? new ArraySegment<byte>(buffer.ToArray())
                    : new ArraySegment<byte>(buffer.GetBuffer(), 0, (int)buffer.Length);
            }

            await buffer.WriteChunkAsync(chunk, 0, n, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsTaskDataName(string fileName) => string.Equals(fileName, TaskDataFileName, StringComparison.OrdinalIgnoreCase);

    private static string FileNameOf(string path) => path.Substring(path.LastIndexOf('/') + 1);

    private static string FolderOf(string path) => path.Substring(0, path.LastIndexOf('/') + 1);

    private static int Depth(string path) => path.Count(c => c == '/');
}
