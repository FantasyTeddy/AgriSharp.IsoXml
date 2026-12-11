using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Storage;

/// <summary>
/// Reads a task data set from a zip archive, either a file or a stream. A zip file is not kept open
/// between operations. A stream must stay open, readable and seekable for as long as files of the set are
/// read: by every save and every read of a TimeLog or other file, unless the set was loaded with
/// <see cref="LoadOptions.Detach"/>. Only the library's .NET 10 build checks entries against their stored checksum
/// while they are read; the .NET Standard 2.0 build, which .NET Framework and .NET 8 and 9 use, does not.
/// </summary>
/// <remarks>
/// Each call reads the archive's directory again, because the archive is not kept open. A save reads all files with one
/// directory read, but reading many files one by one (e.g. thousands of TimeLogs through
/// <see cref="TaskDataSetFiles.OpenReadAsync"/>) takes time that grows with the number of entries for each file; load
/// with <see cref="LoadOptions.Detach"/> to read such files from memory instead.
/// </remarks>
public sealed class ZipTaskDataSource : ITaskDataSource, IBatchingSource
{
    private const string StreamClosedMessage =
        "The source stream of this task data set was closed. Keep it open as long as the set is used, or load with LoadOptions.Detach = true.";

    private readonly string? _filePath;
    private readonly Stream? _stream;
    private readonly long _start;

    /// <summary>Creates a source for the zip file <paramref name="filePath"/>.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public ZipTaskDataSource(string filePath)
    {
        Guard.NotNull(filePath);
        _filePath = Path.GetFullPath(filePath);
        if (!File.Exists(_filePath))
        {
            throw new FileNotFoundException($"The file '{_filePath}' does not exist.", _filePath);
        }
    }

    /// <summary>
    /// Creates a source for a zip archive in <paramref name="stream"/>, starting at its current position.
    /// The caller keeps the stream open.
    /// </summary>
    /// <exception cref="ArgumentException">The stream is not readable and seekable.</exception>
    public ZipTaskDataSource(Stream stream)
    {
        Guard.NotNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("The stream must be readable and seekable.", nameof(stream));
        }

        _stream = stream;
        _start = stream.Position;
    }

    internal Stream? SourceStream => _stream;

    internal string? FilePath => _filePath;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The source stream was closed.</exception>
    /// <exception cref="IsoXmlFormatException">The archive is damaged.</exception>
    public async ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default)
    {
        var archive = await OpenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var files = new List<TaskDataFile>();
            foreach (var entry in archive.Entries)
            {
                files.Add(new TaskDataFile(entry.Key, entry.Value.Length));
            }

            return files;
        }
        finally
        {
            await archive.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The source stream was closed.</exception>
    /// <exception cref="IsoXmlFormatException">The archive is damaged.</exception>
    public async ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(path);
        var archive = await OpenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var content = await archive.OpenEntryAsync(path, cancellationToken).ConfigureAwait(false);
            return new OwningStream(content, archive);
        }
        catch
        {
            await archive.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc/>
    async ValueTask<IReadSession> IBatchingSource.BeginBatchAsync(CancellationToken cancellationToken) =>
        await OpenAsync(cancellationToken).ConfigureAwait(false);

    private async ValueTask<OpenArchive> OpenAsync(CancellationToken cancellationToken)
    {
        Stream view;
        Stream? file = null;
        if (_stream is not null)
        {
            if (!_stream.CanRead)
            {
                throw new InvalidOperationException(StreamClosedMessage);
            }

            view = new OffsetStream(_stream, _start);
        }
        else
        {
            file = new FileStream(_filePath!, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
            view = file;
        }

        try
        {
            view.Position = 0;
#if NET
            var archive = await ZipArchive.CreateAsync(view, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken).ConfigureAwait(false);
#else
            await Task.CompletedTask.ConfigureAwait(false);
            var archive = new ZipArchive(view, ZipArchiveMode.Read, leaveOpen: true);
#endif
            return new OpenArchive(archive, file);
        }
        catch (ObjectDisposedException ex) when (_stream is not null)
        {
            throw new InvalidOperationException(StreamClosedMessage, ex);
        }
        catch (InvalidDataException ex)
        {
            file?.Dispose();
            throw new IsoXmlFormatException("The zip archive is damaged: its list of entries cannot be read.", ex);
        }
        catch
        {
            file?.Dispose();
            throw;
        }
    }

    /// <summary>An open archive with its entries indexed by normalized path; also the read session of a batch.</summary>
    private sealed class OpenArchive : IReadSession, IDisposable
    {
        private readonly ZipArchive _archive;
        private readonly Stream? _file;

        public OpenArchive(ZipArchive archive, Stream? file)
        {
            _archive = archive;
            _file = file;
            foreach (var entry in archive.Entries)
            {
                // Folder entries end with a slash and have no content. Some tools write backslashes.
                var name = entry.FullName;
                if (name.Length == 0 || name[name.Length - 1] is '/' or '\\')
                {
                    continue;
                }

                // The first of several entries with the same name wins, as in ZipArchive.GetEntry.
                var path = StoragePaths.Normalize(name);
#if NET
                _ = Entries.TryAdd(path, entry);
#else
                if (!Entries.ContainsKey(path))
                {
                    Entries.Add(path, entry);
                }
#endif
            }
        }

        public Dictionary<string, ZipArchiveEntry> Entries { get; } = new(StringComparer.Ordinal);

        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken) => OpenEntryAsync(path, cancellationToken);

        public async ValueTask<Stream> OpenEntryAsync(string path, CancellationToken cancellationToken)
        {
            if (!Entries.TryGetValue(path, out var entry))
            {
                throw new FileNotFoundException($"The archive has no entry '{path}'.", path);
            }

            try
            {
#if NET
                // .NET stops decompressing at the declared size, so a lying size can only be caught by the checksum.
                return new Crc32CheckingStream(await entry.OpenAsync(cancellationToken).ConfigureAwait(false), path, entry.Crc32);
#else
                await Task.CompletedTask.ConfigureAwait(false);
                return entry.Open();
#endif
            }
            catch (InvalidDataException ex)
            {
                throw new IsoXmlFormatException($"The zip entry '{path}' is damaged, encrypted, or uses a compression method that is not supported.", ex);
            }
        }

        public void Dispose()
        {
            _archive.Dispose();
            _file?.Dispose();
        }

        public async ValueTask DisposeAsync()
        {
#if NET
            await _archive.DisposeAsync().ConfigureAwait(false);
#else
            _archive.Dispose();
#endif
            if (_file is not null)
            {
                await _file.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// Writes a task data set as a zip archive, to a file or to a stream. A file is written to a temporary
/// file next to the target, which replaces the target when the write is committed. A stream is written
/// directly at its current position and is not closed; if saving fails, its content is incomplete. A seekable
/// stream is cut off after the archive when the write is committed.
/// Nothing happens until the first file is created.
/// </summary>
public sealed class ZipTaskDataTarget : ITaskDataTarget
{
    private readonly string? _targetPath;
    private readonly bool _overwrite;
    private readonly Stream? _callerStream;
    private string? _tempPath;
    private Stream? _output;
    private ZipArchive? _archive;
    private bool _archiveClosed;
    private bool _outputClosed;
    private bool _finished;
    private bool _keepTemp;

    /// <summary>Creates a target for the zip file <paramref name="filePath"/>.</summary>
    /// <param name="filePath">The zip file to write.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    public ZipTaskDataTarget(string filePath, bool overwrite = false)
    {
        Guard.NotNull(filePath);
        _targetPath = Path.GetFullPath(filePath);
        _overwrite = overwrite;
    }

    /// <summary>Creates a target that writes a zip archive into <paramref name="stream"/>, which stays open.</summary>
    /// <exception cref="ArgumentException">The stream is not writable.</exception>
    public ZipTaskDataTarget(Stream stream)
    {
        Guard.NotNull(stream);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("The stream must be writable.", nameof(stream));
        }

        _callerStream = stream;
    }

    internal string? FilePath => _targetPath;

    internal Stream? CallerStream => _callerStream;

    /// <inheritdoc/>
    /// <exception cref="IOException">The file exists and may not be replaced.</exception>
    public async ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(path);
        var archive = Start();
        var entry = archive.CreateEntry(StoragePaths.Normalize(path), CompressionLevel.Optimal);
#if NET
        return await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
#else
        await Task.CompletedTask.ConfigureAwait(false);
        return entry.Open();
#endif
    }

    /// <inheritdoc/>
    public async ValueTask CommitAsync(CancellationToken cancellationToken = default)
    {
        var archive = Start();
        cancellationToken.ThrowIfCancellationRequested();
#if NET
        await archive.DisposeAsync().ConfigureAwait(false);
#else
        archive.Dispose();
#endif
        _archiveClosed = true;
        await _output!.FlushAsync(cancellationToken).ConfigureAwait(false);

        if (_targetPath is null)
        {
            // Older, longer content after the archive would make it unreadable: zip readers search from the end.
            if (_output.CanSeek)
            {
                _output.SetLength(_output.Position);
            }
        }
        else
        {
            await _output.DisposeAsync().ConfigureAwait(false);
            _outputClosed = true;
            try
            {
                StoragePaths.MoveIntoPlace(_tempPath!, _targetPath, _overwrite);
            }
            catch (NewContentKeptException)
            {
                _keepTemp = true;
                throw;
            }
        }

        _finished = true;
    }

    /// <summary>Discards the written archive unless the target was committed. A caller's stream is not closed.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        if (_targetPath is null || _output is null)
        {
            return;
        }

        // Each step is tried on its own, so that a failure here neither hides the original error nor leaves the
        // temporary file behind.
        if (!_archiveClosed)
        {
            try
            {
                _archive?.Dispose();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or ObjectDisposedException)
            {
                // The archive is discarded anyway.
            }
        }

        if (!_outputClosed)
        {
            try
            {
                await _output.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // The file is deleted below.
            }
        }

        try
        {
            if (!_keepTemp)
            {
                File.Delete(_tempPath!);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary file is ignored when sets are loaded.
        }
    }

    private ZipArchive Start()
    {
        if (_finished || _archiveClosed)
        {
            throw new InvalidOperationException("The target has already been committed or disposed.");
        }

        if (_archive is not null)
        {
            return _archive;
        }

        if (_callerStream is not null)
        {
            // Zip offsets are positions in the stream; a view that starts at the current position keeps them
            // relative to the archive, so it can be read back from there.
            _output = _callerStream.CanSeek ? new OffsetStream(_callerStream, _callerStream.Position) : _callerStream;
        }
        else
        {
            if (Directory.Exists(_targetPath))
            {
                throw new IOException($"'{_targetPath}' is a folder, not a file.");
            }

            if (File.Exists(_targetPath) && !_overwrite)
            {
                throw new IOException($"The file '{_targetPath}' already exists. Set SaveOptions.Overwrite (or pass overwrite: true to the target) to replace it.");
            }

            var folder = Path.GetDirectoryName(_targetPath) ?? throw new IOException($"'{_targetPath}' has no parent folder.");
            Directory.CreateDirectory(folder);
            _tempPath = Path.Combine(folder, StoragePaths.TempName(Path.GetFileName(_targetPath!)));
            _output = new FileStream(_tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous);
        }

        _archive = new ZipArchive(_output, ZipArchiveMode.Create, leaveOpen: true);
        return _archive;
    }
}

/// <summary>A stream that disposes the archive (and file) it was opened from when it is disposed.</summary>
internal sealed class OwningStream(Stream inner, IDisposable owner) : Stream
{
    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        inner.ReadChunkAsync(buffer, offset, count, cancellationToken).AsTask();

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        inner.ReadAsync(buffer, cancellationToken);
#endif

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
            owner.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// A view of a seekable stream from a start position on, so that a zip archive can begin anywhere in a
/// caller's stream. Positions are relative to the start. Disposing the view leaves the stream open.
/// </summary>
internal sealed class OffsetStream(Stream inner, long start) : Stream
{
    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => inner.Length - start;

    public override long Position
    {
        get => inner.Position - start;
        set => inner.Position = start + value;
    }

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        inner.ReadChunkAsync(buffer, offset, count, cancellationToken).AsTask();

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        inner.ReadAsync(buffer, cancellationToken);
#endif

    public override long Seek(long offset, SeekOrigin origin) => origin switch
    {
        SeekOrigin.Begin => inner.Seek(start + offset, SeekOrigin.Begin) - start,
        _ => inner.Seek(offset, origin) - start,
    };

    public override void Flush() => inner.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

    public override void SetLength(long value) => inner.SetLength(start + value);

    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        inner.WriteChunkAsync(buffer, offset, count, cancellationToken).AsTask();

#if NET
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        inner.WriteAsync(buffer, cancellationToken);
#endif
}
