using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Storage;

/// <summary>
/// Keeps the files of a task data set in memory. It can be read from and written to, e.g. for tests,
/// for sets built in code, or as the place a loaded set is detached into. As a target, a commit replaces the whole
/// content; a set loaded from the store and saved back updates it in place (<see cref="IUpdatableTaskDataSource"/>).
/// </summary>
/// <remarks>
/// <para>
/// Like <see cref="MemoryStream(byte[])"/>, the store keeps the arrays it is given and returns its own
/// arrays without copying them. Do not change an array after passing it in or receiving it.
/// </para>
/// <para>
/// Paths are matched exactly, including case; the library itself matches file names of a set ignoring case.
/// Disposing the store only discards files written since the last commit; the store stays usable. If a save
/// into the store fails, its pending files are discarded as well.
/// </para>
/// </remarks>
public sealed class MemoryTaskDataStore : IUpdatableTaskDataSource, ITaskDataTarget
{
    private readonly object _lock = new();
    private Dictionary<string, ArraySegment<byte>> _files = new(StringComparer.Ordinal);
    private Dictionary<string, ArraySegment<byte>>? _pending;

    /// <summary>The paths of all committed files.</summary>
    public IReadOnlyCollection<string> Paths
    {
        get
        {
            lock (_lock)
            {
                return _files.Keys.ToArray();
            }
        }
    }

    /// <summary>Adds or replaces a file directly, without a commit.</summary>
    public void SetFile(string path, byte[] content)
    {
        Guard.NotNull(content);
        SetFile(path, new ArraySegment<byte>(content));
    }

    /// <summary>Returns the content of a committed file.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public byte[] GetFile(string path)
    {
        var content = GetSegment(path);
        return content.Offset == 0 && content.Count == content.Array!.Length ? content.Array : content.ToArray();
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            IReadOnlyList<TaskDataFile> files = _files.Select(f => new TaskDataFile(f.Key, f.Value.Count)).ToList();
            return new ValueTask<IReadOnlyList<TaskDataFile>>(files);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default)
    {
        var content = GetSegment(path);
        Stream stream = new MemoryStream(content.Array!, content.Offset, content.Count, writable: false);
        return new ValueTask<Stream>(stream);
    }

    /// <inheritdoc/>
    /// <remarks>Files created here replace the whole content of the store when the write is committed.</remarks>
    public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(path);
        var key = StoragePaths.Normalize(path);
        lock (_lock)
        {
            _pending ??= new Dictionary<string, ArraySegment<byte>>(StringComparer.Ordinal);
        }

        Stream stream = new CapturingStream(content =>
        {
            lock (_lock)
            {
                _pending![key] = content;
            }
        });
        return new ValueTask<Stream>(stream);
    }

    /// <inheritdoc/>
    public ValueTask CommitAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _files = _pending ?? new Dictionary<string, ArraySegment<byte>>(StringComparer.Ordinal);
            _pending = null;
        }

        return default;
    }

    /// <inheritdoc/>
    public ValueTask<ITaskDataUpdate> BeginUpdateAsync(CancellationToken cancellationToken = default) => new(new Update(this));

    /// <summary>Discards files written since the last commit.</summary>
    public ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            _pending = null;
        }

        return default;
    }

    /// <summary>Discards files written since the last commit, e.g. after a failed save.</summary>
    internal void DiscardPending()
    {
        lock (_lock)
        {
            _pending = null;
        }
    }

    /// <summary>Adds or replaces a file with a part of an array, without copying it.</summary>
    internal void SetFile(string path, ArraySegment<byte> content)
    {
        Guard.NotNull(path);
        lock (_lock)
        {
            _files[StoragePaths.Normalize(path)] = content;
        }
    }

    private ArraySegment<byte> GetSegment(string path)
    {
        Guard.NotNull(path);
        lock (_lock)
        {
            return _files.TryGetValue(StoragePaths.Normalize(path), out var content)
                ? content
                : throw new FileNotFoundException($"The store has no file '{path}'.", path);
        }
    }

    /// <summary>An update of the store: created files and deletions take effect together on commit.</summary>
    private sealed class Update(MemoryTaskDataStore store) : ITaskDataUpdate
    {
        private readonly Dictionary<string, ArraySegment<byte>> _created = new(StringComparer.Ordinal);
        private readonly HashSet<string> _deleted = new(StringComparer.Ordinal);
        private bool _finished;

        public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default)
        {
            Guard.NotNull(path);
            ThrowIfFinished();
            var key = StoragePaths.Normalize(path);
            Stream stream = new CapturingStream(content =>
            {
                lock (_created)
                {
                    _created[key] = content;
                }
            });
            return new ValueTask<Stream>(stream);
        }

        public ValueTask DeleteAsync(string path, CancellationToken cancellationToken = default)
        {
            Guard.NotNull(path);
            ThrowIfFinished();
            _ = _deleted.Add(StoragePaths.Normalize(path));
            return default;
        }

        public ValueTask CommitAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfFinished();
            lock (store._lock)
            {
                var files = new Dictionary<string, ArraySegment<byte>>(store._files, StringComparer.Ordinal);
                foreach (var path in _deleted)
                {
                    _ = files.Remove(path);
                }

                lock (_created)
                {
                    foreach (var created in _created)
                    {
                        files[created.Key] = created.Value;
                    }
                }

                store._files = files;
            }

            _finished = true;
            return default;
        }

        public ValueTask DisposeAsync()
        {
            _finished = true;
            return default;
        }

        private void ThrowIfFinished()
        {
            if (_finished)
            {
                throw new InvalidOperationException("The update has already been committed or disposed.");
            }
        }
    }

    private sealed class CapturingStream(Action<ArraySegment<byte>> onClose) : MemoryStream
    {
        private bool _closed;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                _closed = true;
                onClose(new ArraySegment<byte>(GetBuffer(), 0, (int)Length));
            }

            base.Dispose(disposing);
        }
    }
}
