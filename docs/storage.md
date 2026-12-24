# Storage

A task data set is a `TASKDATA.XML` and the files directly next to it. Subfolders are not part of the set (ISOX5003).
The storage types are in the `AgriSharp.IsoXml.Storage` namespace.

## Loading

| Call | Reads |
|---|---|
| `TaskDataSet.LoadAsync(path)` | A folder, a zip file, or a single XML file |
| `TaskDataSet.LoadAsync(stream)` | A zip archive or a single XML file, from the stream's current position |
| `TaskDataSet.LoadAsync(source)` | Any `ITaskDataSource`: `DirectoryTaskDataSource`, `ZipTaskDataSource`, `MemoryTaskDataStore`, or your own |

A single XML file loaded by its path brings only the files it references: the files of its TimeLogs, grids, binary point
files and attached files, and its external files. Other files next to it are not part of the set (ISOX5008); load the
folder to include them.

A loaded set reads its other files from the source when they are needed: on every save and every read of a TimeLog,
grid or file. The source must stay available. For a stream, that depends on what it holds and whether it can seek:

- A seekable stream holding a zip archive is read on demand. Keep it open as long as the set is used, or load with
  `LoadOptions.Detach`, which copies all files into memory so that the set no longer depends on its source.
- Any other stream (one that cannot seek, or one holding a single XML file) is read into memory while loading. It may
  be closed afterwards. `Detach` is not needed; for a zip it would only copy the files a second time.

```csharp
using var stream = File.OpenRead("TASKDATA.zip");
var set = (await TaskDataSet.LoadAsync(stream, new LoadOptions { Detach = true })).TaskDataSet;
```

A stream that cannot seek states no length, so the buffer it is read into grows while reading and briefly takes up to
about three times the stream's size. If you know the length, for example the size of a file uploaded in a browser,
copy the stream into a `MemoryStream` of that capacity and load that instead. It is seekable, so keep it with the set;
the set reads its files from it, so the archive is not copied again:

```csharp
var buffer = new MemoryStream(capacity: (int)knownLength);
await upload.CopyToAsync(buffer);
buffer.Position = 0;
var set = (await TaskDataSet.LoadAsync(buffer)).TaskDataSet; // keep buffer as long as set is used
```

A zip source reads the archive's directory again for each file. To read many files one by one, load with `Detach`.

Only the library's .NET 10 build checks each zip entry against its stored checksum while reading it. The .NET Standard
2.0 build, which .NET Framework and .NET 8 and 9 use, reads a damaged entry of the right size without noticing.

## Saving

| Call | Writes |
|---|---|
| `SaveAsync()` | Back to the source the set was loaded from |
| `SaveAsync(path)` | A zip file if the path ends in `.zip`, a single XML file if it ends in `.xml`, otherwise a folder (the one that contains `TASKDATA.XML`) |
| `SaveZipAsync(stream)` | A zip archive into the stream |
| `SaveXmlAsync(stream)` | Only `TASKDATA.XML` into the stream |
| `SaveAsync(target)` | Any `ITaskDataTarget`: `DirectoryTaskDataTarget`, `ZipTaskDataTarget`, `MemoryTaskDataStore`, or your own |

A single XML file holds no other files of the set, such as TimeLogs. Each save that leaves files out reports
ISOX5010, an error. Save as a folder or zip file to keep them.

A save writes the set even when it reports errors; it does not stop at the first problem. Elements are written as
they are: an invalid value as it was read, and a reference that names no element with its ID. Such a value is reported
again (ISOX1001), and so is an external file reference with an invalid name (ISOX5018). What a save cannot write is
reported: a required attribute without a value (ISOX1005), a reference to an element without an ID (ISOX2004), the
other files of a single XML file (ISOX5010), a file the set cannot use (ISOX5004), and a missing or unreadable external
file it leaves out (ISOX5015, ISOX5016, with `FileOutcome.LeftOut` or `LeftOutUnreadable` as their argument; one it
keeps is saved unchanged). The table below shows this file by file. A file that is damaged but was not checked while loading, because the set was loaded
without `LoadOptions.Detach`, makes the save throw instead. With `SaveOptions.Strict`, a save that reports errors
writes nothing; see [Strict mode and exceptions](working-with-diagnostics.md#strict-mode-and-exceptions).

The caller disposes a target. The built-in targets take their own `overwrite` parameter:

```csharp
await using var target = new ZipTaskDataTarget("export.zip", overwrite: true);
await set.SaveAsync(target);
```

`SaveAsync()` throws `InvalidOperationException` for a set created in code or loaded from a stream; use a path,
a stream or a target instead.

### What a save writes, file by file

What happens to each file of a loaded set depends on the kind of save. "Elsewhere" is a folder, zip file, stream or
target other than the set's own source; Merge is `SaveOptions.ExternalFiles = ExternalFilesMode.Merge`. Saving to the
`TASKDATA.XML` path of a set loaded from a folder updates that folder, so it is a save over the own source, not into a
single XML file. The diagnostic named in a cell reports the file in that save; ISOX5015, ISOX5016 and ISOX5030 state
the outcome as a `FileOutcome` argument.

| File | Over its own source | Elsewhere | Elsewhere, Merge | Single XML file |
|---|---|---|---|---|
| `TASKDATA.XML` | Written | Written | Written, with the elements of the external files | Written, with the elements of the external files |
| External file, read | Written | Written | Not written; its elements are in `TASKDATA.XML` | Not written; its elements are in `TASKDATA.XML` |
| External file that could not be read | Kept unchanged (ISOX5016) | Saved unchanged (ISOX5016); left out with its reference if the set was loaded with `Detach` and its content could not be read at all | Left out with its reference (ISOX5016) | Left out with its reference (ISOX5016) |
| External file that is missing | Reference kept (ISOX5015) | Reference kept (ISOX5015) | Reference left out (ISOX5015) | Reference left out (ISOX5015) |
| Link list | Written | Written | Written | Left out (ISOX5010) |
| Link list that could not be read | Kept unchanged (ISOX5030) | Saved unchanged (ISOX5030); left out if the set was loaded with `Detach` and its content could not be read at all | Same as elsewhere | Left out (ISOX5030, ISOX5010) |
| Other file (`Files`) | Written if added, replaced or missing there; otherwise kept | Written | Written | Left out (ISOX5010) |
| Other file that is not available | Kept unchanged (ISOX5011) | Left out (ISOX5004) | Left out (ISOX5004) | Left out (ISOX5004) |

A file is not available if its name cannot be written on every file system, or if loading with `LoadOptions.Detach`
found it damaged or too large or could not read it. Without `Detach`, the other files are not checked while loading: a
damaged or too large one makes a save that copies it throw. Every save copies them except a save into a single XML
file and a save over the set's own folder or `MemoryTaskDataStore`, which does not read files that have not changed.
Such a save writes nothing to a path or target; `SaveZipAsync` has written part of the archive into the stream, which
should then be discarded.

### Overwrite and saving over the source

A save to a path writes files under temporary names first, so a failed save leaves the target as it was. Only if the
final renames into a folder fail halfway can some new files stand next to the previous `TASKDATA.XML`, which is renamed
last.

- A new or empty folder receives the files without further options.
- An existing zip or XML file, or a folder with content, needs `SaveOptions.Overwrite`. A zip or XML file is replaced
  as a whole. A folder is used only if it contains a `TASKDATA.XML`, so that a wrong path cannot touch unrelated
  files. ISOXML files (short names ending in `.XML` or `.BIN`) that the new set does not contain are removed; other
  files and subfolders are left alone.
- The folder, XML file or zip file the set was loaded from needs no `Overwrite`. The save updates it and keeps every
  file that is not part of the set. A folder gets only what changed: `TASKDATA.XML`, files added or replaced through
  `Files`, and files of the set that are missing there. Files removed through `Files` are deleted. A zip file is
  rewritten without the removed files.

`Overwrite` does not apply to streams and targets. A built-in target that writes to the set's own source updates it
as described above, whatever its `overwrite` parameter. A custom target cannot be recognised and must not write over
the set's own source.

## Single-threaded hosts

Loading, saving, validating and reading files, grids and TimeLogs await only when they wait for storage. Data that is
already in memory (a `MemoryStream`, a stream read into memory, a `MemoryTaskDataStore`, a set loaded with `Detach`),
saved to memory, is processed without ever yielding. On a
host with a single thread, such as Blazor WebAssembly, the page then does not update until the operation ends; for a
large set that can take seconds. When reading TimeLog records, yield now and then (see
[TimeLogs](timelogs.md#reading)).

A save first prepares the XML files in memory, then writes all files to the output stream in small pieces. A stream
that pauses now and then keeps the page responsive while they are written and compressed:

```csharp
/// <summary>Pauses every megabyte written (after compression), so that a single-threaded host can update the page.</summary>
sealed class PausingStream(Stream inner) : Stream
{
    private long _sincePause;

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await inner.WriteAsync(buffer, cancellationToken);
        _sincePause += buffer.Length;
        if (_sincePause >= 1024 * 1024)
        {
            _sincePause = 0;
            await Task.Delay(1, cancellationToken);
        }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
```

```csharp
using var buffer = new MemoryStream();
await set.SaveZipAsync(new PausingStream(buffer));
// buffer now holds the zip archive, e.g. for a download
```

Loading reads its files in small pieces too, so a seekable input stream that pauses in `ReadAsync` works the same
way. Some steps cannot be broken up: loading parses each XML file in one go, a save prepares its XML files and checks
references in one go, and validation checks the whole set without pausing. For a TASKDATA.XML of a few megabytes
these are short moments; preparing one of 24 MB for a save took about a second on a desktop, and takes longer in a
browser.

## MemoryTaskDataStore

`MemoryTaskDataStore` is a source and a target in memory, e.g. for tests, for sets built in code, or to copy a set.

```csharp
var store = new MemoryTaskDataStore();
store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(xml));
var set = (await TaskDataSet.LoadAsync(store)).TaskDataSet;
byte[] content = store.GetFile("TASKDATA.XML");
```

As a target, a commit replaces the whole content. A set loaded from the store and saved back updates it in place.
The store keeps the arrays it is given and returns its own arrays without copying, so do not change them. Paths are
matched exactly, including case.

## Custom sources and targets

Implement `ITaskDataSource` to load from storage the library does not know: `ListFilesAsync` lists all files with
paths relative to the root and `/` as separator, and `OpenReadAsync` opens one. The library finds `TASKDATA.XML`
and matches names ignoring case. Give the exact length in `TaskDataFile`, or `null` if the storage does not know it;
a file longer or shorter than its stated length is treated as damaged.

Implement `IUpdatableTaskDataSource` as well so that saving back writes only what changed. `BeginUpdateAsync`
returns an `ITaskDataUpdate` that creates and deletes files and makes them take effect on `CommitAsync`. The library
creates `TASKDATA.XML` last; the storage should make files visible in that order if it can.

Implement `ITaskDataTarget` to save to such storage: the library creates one file at a time and disposes its stream
before creating the next, then calls `CommitAsync`. Nothing should become visible before the commit, and disposing
without a commit should discard what was written.

See [CustomSource.cs](../samples/AgriSharp.IsoXml.Samples/CustomSource.cs) and
[CustomTarget.cs](../samples/AgriSharp.IsoXml.Samples/CustomTarget.cs).

## Binary and other files

`set.Files` (`TaskDataSetFiles`) lists the other files of the set, such as `TLG00001.BIN` or `GRD00001.BIN`. Names
are matched ignoring case.

```csharp
foreach (var file in set.Files)
{
    Console.WriteLine($"{file.Name}: {file.Length} bytes, available: {file.IsAvailable}");
}

using (var stream = await set.Files.OpenReadAsync("TLG00001.BIN")) { /* ... */ }
set.Files.Set("GRD00002.BIN", bytes);              // add or replace from memory
await set.Files.SetAsync("GRD00003.BIN", stream);  // read from a stream into memory
set.Files.SetFromFile("TLG00002.BIN", path);       // read from disk on each save
set.Files.Remove("TLG00009.BIN");
```

Changes take effect when the set is saved. References to files in the task data are not changed. A file is not
available (ISOX5004) if its name cannot be written on every file system, or if loading with `Detach` found it damaged
or too large; without `Detach`, a file is read only when it is needed. It is left out of a save elsewhere and kept unchanged by a
save over the set's own source (ISOX5011). Give it new content or remove it to resolve this.

## External files

External files (`XFR`, e.g. `TSK00001.XML`) hold elements outside `TASKDATA.XML`. Loading reads their elements into
`set.TaskData` where they are referenced. They are not listed in `Files`; `set.ExternalFiles` lists them (each
access works the list out anew, so keep it in a variable rather than reading the property repeatedly).

- `GetExternalFile(element)` returns the external file an element is saved in, or `null` for `TASKDATA.XML`.
- `MoveToExternalFile(element, "TSK00002")` and `MoveToTaskData(element)` change where an element is saved.
- `RemoveExternalFile("TSK00001")` places its elements in `TASKDATA.XML` and drops the reference.

`SaveOptions.ExternalFiles` decides how they are saved: `ExternalFilesMode.Preserve` (the default) writes each
element to its file, `ExternalFilesMode.Merge` writes all elements to `TASKDATA.XML`. A single XML file always merges
them. The set keeps the placement either way.

The schema names external files with the code of a kind an external file may hold. Some real sets also keep their
attached files or task controller capabilities in one (`AFE00000.XML`, `TCC00000.XML`), which the schema does not
allow. Loading reads them all the same and reports the reference (ISOX5018), as does every save that writes it; to save
a valid set, call `RemoveExternalFile("TCC00000")`. A reference with any other invalid name reads no file.

## All files of a source

The set lists what it made of its files: `Files` every file next to `TASKDATA.XML` except the external files it
references and the link list, `ExternalFiles` the external files it saves, and `LinkList` the link list. To show every
file as it is stored, list the source the set was loaded from with `ListFilesAsync()`: each file's path and length,
which is `null` for a folder (use `FileInfo`). For a stream, load a zip through a `ZipTaskDataSource` to list it; a
single XML file has nothing else to list.

Loading reports an external file or link list it could not read with the file's path in `Location.FilePath`. Other
files are read only when they are needed: at load, `Files` gives a reason only for a name that cannot be written on
every file system. Load with `LoadOptions.Detach` to have damaged and too large files found at load as well.

```csharp
var source = new ZipTaskDataSource(stream); // keep the stream open as long as the set is used
var result = await TaskDataSet.LoadAsync(source);
var notRead = result.Diagnostics
    .Where(d => d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable || d.Descriptor == IsoXmlDiagnostics.LinkListUnreadable)
    .ToLookup(d => d.Location.FilePath);
var files = await source.ListFilesAsync();
foreach (var file in files)
{
    var name = file.Path.Substring(file.Path.LastIndexOf('/') + 1);
    var reason = notRead[file.Path].FirstOrDefault()?.Message ?? result.TaskDataSet.Files.Find(name)?.UnavailableReason;
    Console.WriteLine($"{file.Path}: {file.Length} bytes{(reason is null ? "" : $", not read: {reason}")}");
}
```

The listing holds every file of the source, also those that are not part of the set: files outside the folder of
`TASKDATA.XML`, such as those in subfolders (ISOX5003) or next to another `TASKDATA.XML` (ISOX5002 names the one
used), and the second of two names that differ only in case (ISOX5005). The snippet does not tell them apart; compare
the folder and the exact name if that matters. The `TASKDATA.XML` that loading used is the path in ISOX5002's
argument `{1}` (also its `Location.FilePath`) if loading reported several; otherwise it is the one `TASKDATA.XML` in
the listing:

```csharp
var used = result.Diagnostics.FirstOrDefault(d => d.Descriptor == IsoXmlDiagnostics.MultipleTaskDataFiles)?.Location.FilePath
    ?? files.First(f => f.Path.Substring(f.Path.LastIndexOf('/') + 1).Equals("TASKDATA.XML", StringComparison.OrdinalIgnoreCase)).Path;
var folder = used.Substring(0, used.LastIndexOf('/') + 1); // "" or e.g. "TASKDATA/"
```

## Size limits

| Option | Default | Limits |
|---|---|---|
| `LoadOptions.MaxXmlFileSize` | 512 MB | Each XML file of the task data, including the link list (TimeLog headers count against `MaxSetSize`). A larger `TASKDATA.XML` cannot be loaded; a larger external file is reported as unreadable (ISOX5016), a larger link list too (ISOX5030). |
| `LoadOptions.MaxSetSize` | 4 GB | Bytes read from the set's files in one operation: loading with `Detach`, a later save, and `Files.SetAsync` |

Only bytes actually read count; sizes that a zip or custom source declares are not trusted. Exceeding a limit throws
`IsoXmlLimitExceededException`, whose `LimitName` and `Limit` name the limit.

An XML file whose elements are nested more than 256 levels deep is not read either, whatever its size, as it could take
very long to load and grow to gigabytes when saved. This limit is the library's and fixed; the standard's own elements
nest a few levels deep. It is treated like a file that is not well-formed: loading such a `TASKDATA.XML` and opening a
TimeLog with such a header throw `IsoXmlFormatException`; an external file, a link list, and a header that validation
reads are reported as unreadable (ISOX5016, ISOX5030, ISOX5032).

## Encoding

Saving writes XML files as UTF-8. Loading reads a file in another declared encoding and reports it (ISOX5001). A file
that states no encoding or claims UTF-8 but is not valid UTF-8 is read with each invalid place replaced by U+FFFD, and
an error is reported (ISOX5006), also on every later save. If the real encoding is known, set `LoadOptions.Encoding`:

```csharp
// On .NET (not .NET Framework), register code pages once first.
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var options = new LoadOptions { Encoding = Encoding.GetEncoding(1250) };
```
