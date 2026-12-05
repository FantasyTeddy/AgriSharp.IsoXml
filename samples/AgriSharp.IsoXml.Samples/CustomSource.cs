using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Loads a set from storage the library does not know, by implementing <see cref="ITaskDataSource"/>:
/// list the files, open one. Here the storage is a blob container in which each set lives under a prefix,
/// as is common in cloud storage; a dictionary stands in for the real client library. The source also implements
/// <see cref="IUpdatableTaskDataSource"/>, so that saving the set back writes only the blobs that changed.
/// </summary>
public static class CustomSource
{
    public static async Task RunAsync(TextWriter output)
    {
        var container = new Dictionary<string, byte[]>
        {
            ["farm-42/TASKDATA.XML"] = Encoding.UTF8.GetBytes(
                """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><CTR A="CTR1" B="Miller" /></ISO11783_TaskData>"""),
            ["farm-42/TLG00001.BIN"] = new byte[1024],
            ["farm-77/TASKDATA.XML"] = Encoding.UTF8.GetBytes("<not this set />"),
        };

        var loaded = await TaskDataSet.LoadAsync(new BlobContainerSource(container, "farm-42/"));
        var set = loaded.TaskDataSet;

        // Copy the set somewhere else, e.g. into memory; the TimeLog is read from the source while saving.
        var copy = new MemoryTaskDataStore();
        await set.SaveAsync(copy);
        output.WriteLine($"Customer {set.TaskData.Customers[0].LastName}, files: {string.Join(", ", set.Files.Select(f => $"{f.Name} ({f.Length} bytes)"))}");

        // Add a file and save the set back: only the new blob and TASKDATA.XML are uploaded, the TimeLog stays as it is.
        set.Files.Set("GRD00001.BIN", new byte[16]);
        await set.SaveAsync();
        output.WriteLine($"Blobs: {string.Join(", ", container.Keys.OrderBy(k => k, StringComparer.Ordinal))}");
    }

    /// <summary>The files of one set in a blob container: all blobs whose names start with a prefix.</summary>
    private sealed class BlobContainerSource(IDictionary<string, byte[]> container, string prefix) : IUpdatableTaskDataSource
    {
        public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default)
        {
            // Paths are relative to the root of the source, with '/' as separator. The library finds TASKDATA.XML
            // in them and matches names ignoring case. Give the exact length if the storage reports it (it is
            // checked while reading), or null if it does not.
            IReadOnlyList<TaskDataFile> files = container
                .Where(blob => blob.Key.StartsWith(prefix, StringComparison.Ordinal))
                .Select(blob => new TaskDataFile(blob.Key.Substring(prefix.Length), blob.Value.Length))
                .ToList();
            return new ValueTask<IReadOnlyList<TaskDataFile>>(files);
        }

        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default)
        {
            // The library disposes the stream. A real client would download or stream the blob here.
            return container.TryGetValue(prefix + path, out var content)
                ? new ValueTask<Stream>(new MemoryStream(content, writable: false))
                : throw new FileNotFoundException($"The blob '{prefix + path}' does not exist.", path);
        }

        public ValueTask<ITaskDataUpdate> BeginUpdateAsync(CancellationToken cancellationToken = default) =>
            new(new BlobContainerUpdate(container, prefix));
    }

    /// <summary>
    /// Updates the blobs of one set: new content is uploaded under staging names and moved into place on commit, with
    /// the deletions; every other blob is left as it is. Disposing without a commit discards the staged blobs.
    /// </summary>
    /// <remarks>
    /// The rules of <see cref="ITaskDataUpdate"/>: a path that is both created and deleted is kept; TASKDATA.XML should
    /// become visible last; after commit or dispose, calls throw <see cref="InvalidOperationException"/>.
    /// </remarks>
    private sealed class BlobContainerUpdate(IDictionary<string, byte[]> container, string prefix) : ITaskDataUpdate
    {
        private readonly string _staging = prefix.TrimEnd('/') + ".tmp-" + Guid.NewGuid().ToString("N") + "/";
        private readonly List<string> _deletions = [];
        private bool _finished;

        public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default)
        {
            ThrowIfFinished();
            Stream stream = new UploadStream(content => container[_staging + path] = content);
            return new ValueTask<Stream>(stream);
        }

        public ValueTask DeleteAsync(string path, CancellationToken cancellationToken = default)
        {
            ThrowIfFinished();
            _deletions.Add(prefix + path);
            return default;
        }

        public ValueTask CommitAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfFinished();

            // Deletions first, so that a path that is also created is kept; then the staged blobs, TASKDATA.XML last.
            foreach (var deleted in _deletions)
            {
                container.Remove(deleted);
            }

            var staged = container.Keys
                .Where(k => k.StartsWith(_staging, StringComparison.Ordinal))
                .OrderBy(k => k.EndsWith("/TASKDATA.XML", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ToList();
            foreach (var blob in staged)
            {
                container[string.Concat(prefix, blob.AsSpan(_staging.Length))] = container[blob];
                container.Remove(blob);
            }

            _finished = true;
            return default;
        }

        public ValueTask DisposeAsync()
        {
            if (!_finished)
            {
                foreach (var staged in container.Keys.Where(k => k.StartsWith(_staging, StringComparison.Ordinal)).ToList())
                {
                    container.Remove(staged);
                }

                _finished = true;
            }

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

    private sealed class UploadStream(Action<byte[]> upload) : MemoryStream
    {
        private bool _uploaded;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_uploaded)
            {
                _uploaded = true;
                upload(ToArray());
            }

            base.Dispose(disposing);
        }
    }
}
