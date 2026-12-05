using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Samples;

/// <summary>
/// Saves a set into storage the library does not know, by implementing <see cref="ITaskDataTarget"/>. Here the
/// storage is a blob container in which each set lives under a prefix; a dictionary stands in for the real client.
/// </summary>
public static class CustomTarget
{
    public static async Task RunAsync(TextWriter output)
    {
        var container = new Dictionary<string, byte[]>
        {
            ["farm-42/TASKDATA.XML"] = [],    // an older upload, replaced as a whole
            ["farm-42/TLG00009.BIN"] = [],
        };

        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Sample FMIS";
        set.TaskData.ManagementSoftwareVersion = "1.0";
        set.TaskData.Customers.Add(new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" });

        // The caller disposes the target; disposing after a failed save removes what was uploaded.
        await using (var target = new BlobContainerTarget(container, "farm-42/"))
        {
            await set.SaveAsync(target);
        }

        output.WriteLine($"Blobs: {string.Join(", ", container.Keys.OrderBy(k => k, StringComparer.Ordinal))}");
    }
}

/// <summary>
/// Writes the files of one set as blobs under a prefix, all or nothing: files go to a staging prefix first and
/// replace the set under the final prefix only when the write is committed.
/// </summary>
/// <remarks>
/// The rules of <see cref="ITaskDataTarget"/>: the library creates one file at a time and disposes its stream
/// before creating the next; nothing should become visible before <see cref="CommitAsync"/>; disposing without a
/// commit discards what was written; a target is used for one save only.
/// </remarks>
public sealed class BlobContainerTarget(IDictionary<string, byte[]> container, string prefix) : ITaskDataTarget
{
    private readonly string _staging = prefix.TrimEnd('/') + ".tmp-" + Guid.NewGuid().ToString("N") + "/";
    private bool _finished;

    public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_finished, this);

        // Paths are relative to the root of the set, with '/' as separator. A real client would upload the
        // content when the stream is disposed, or stream it directly.
        Stream stream = new UploadStream(content => container[_staging + path] = content);
        return new ValueTask<Stream>(stream);
    }

    public ValueTask CommitAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_finished, this);

        // Replace the set as a whole: remove the old blobs, then move the staged ones into place.
        foreach (var old in BlobsUnder(prefix))
        {
            container.Remove(old);
        }

        foreach (var staged in BlobsUnder(_staging))
        {
            container[string.Concat(prefix, staged.AsSpan(_staging.Length))] = container[staged];
            container.Remove(staged);
        }

        _finished = true;
        return default;
    }

    public ValueTask DisposeAsync()
    {
        if (!_finished)
        {
            // Not committed, e.g. because the save failed: discard the staged blobs.
            foreach (var staged in BlobsUnder(_staging))
            {
                container.Remove(staged);
            }

            _finished = true;
        }

        return default;
    }

    private List<string> BlobsUnder(string folder) =>
        container.Keys.Where(k => k.StartsWith(folder, StringComparison.Ordinal)).ToList();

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
