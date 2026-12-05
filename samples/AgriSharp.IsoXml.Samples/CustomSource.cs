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
/// as is common in cloud storage; a dictionary stands in for the real client library.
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

        // Copy the set somewhere else, e.g. into memory; the TimeLog is read from the source while saving.
        var copy = new MemoryTaskDataStore();
        await loaded.TaskDataSet.SaveAsync(copy);

        output.WriteLine($"Customer {loaded.TaskDataSet.TaskData.Customers[0].LastName}, files: {string.Join(", ", copy.Paths.OrderBy(p => p, StringComparer.Ordinal))}");
    }

    /// <summary>The files of one set in a blob container: all blobs whose names start with a prefix.</summary>
    private sealed class BlobContainerSource(IReadOnlyDictionary<string, byte[]> container, string prefix) : ITaskDataSource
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
    }
}
