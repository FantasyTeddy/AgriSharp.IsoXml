using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AgriSharp.IsoXml.Storage;

/// <summary>A file in a task data source.</summary>
/// <param name="Path">The path relative to the root of the source, with <c>/</c> as separator.</param>
/// <param name="Length">
/// The exact length in bytes, or <see langword="null"/> if the source cannot know it in advance. A known length is
/// checked whenever the file is read: a file that turns out longer or shorter is treated as damaged.
/// The size limits of <see cref="LoadOptions"/> apply either way, since they count the bytes actually read.
/// </param>
public sealed record TaskDataFile(string Path, long? Length);

/// <summary>
/// Where a task data set is read from: a folder, a zip archive, memory, or a custom implementation.
/// The library finds the <c>TASKDATA.XML</c> at any depth and matches file names ignoring case.
/// </summary>
public interface ITaskDataSource
{
    /// <summary>Lists all files of the source, including those in subfolders.</summary>
    ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens a file for reading. <paramref name="path"/> is a path as returned by <see cref="ListFilesAsync"/>.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>
/// Where a task data set is written to. Files are created one at a time, then the write is committed.
/// Disposing a target without committing discards what was written, as far as the target can.
/// </summary>
/// <remarks>
/// The built-in folder and zip-file targets write under temporary names: nothing becomes visible until
/// <see cref="CommitAsync"/>, and they do nothing at all until the first file is created. A zip file is replaced in one
/// step; a folder's files are renamed one by one, <c>TASKDATA.XML</c> last, so a commit that fails halfway can leave
/// some new files next to the previous <c>TASKDATA.XML</c>.
/// A target that writes into a caller's stream is not: if saving fails, the stream holds incomplete
/// content and should be discarded. A target is used for one save only, unless it documents otherwise
/// (as <see cref="MemoryTaskDataStore"/> does).
/// </remarks>
public interface ITaskDataTarget : IAsyncDisposable
{
    /// <summary>
    /// Creates a file and returns a stream to write it. Dispose the stream before creating the next file.
    /// <paramref name="path"/> is relative to the root of the target, with <c>/</c> as separator.
    /// </summary>
    ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Completes the write, replacing an existing target if allowed.</summary>
    ValueTask CommitAsync(CancellationToken cancellationToken = default);
}

/// <summary>Reads several files of a source within one operation, e.g. a save.</summary>
internal interface IReadSession : IAsyncDisposable
{
    ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken);
}

/// <summary>A source that can keep its resources open for the duration of one multi-file operation.</summary>
internal interface IBatchingSource
{
    /// <summary>Starts a session of its own; other operations on the source are not affected by it.</summary>
    ValueTask<IReadSession> BeginBatchAsync(CancellationToken cancellationToken);
}

/// <summary>Starts a read session, sharing one open resource on sources that support it.</summary>
internal static class Batch
{
    public static ValueTask<IReadSession> BeginAsync(ITaskDataSource source, CancellationToken cancellationToken) =>
        source is IBatchingSource batching ? batching.BeginBatchAsync(cancellationToken) : new ValueTask<IReadSession>(new PassThrough(source));

    private sealed class PassThrough(ITaskDataSource source) : IReadSession
    {
        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken) => source.OpenReadAsync(path, cancellationToken);

        public ValueTask DisposeAsync() => default;
    }
}
