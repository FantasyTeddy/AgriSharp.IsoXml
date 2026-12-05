using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Listing, reading, adding, replacing and removing the other files of a set, and saving the changes.</summary>
public sealed class TaskDataSetFilesTests : IDisposable
{
    private const string MinimalXml =
        """<?xml version="1.0" encoding="UTF-8"?><ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><CTR A="CTR1" B="Miller" /></ISO11783_TaskData>""";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "isoxml-files-tests-" + Guid.NewGuid().ToString("N"));

    public TaskDataSetFilesTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static bool IsWindows => Path.DirectorySeparatorChar == '\\';

    // ---- Listing and reading ----------------------------------------------------------------

    [Fact]
    public async Task Lists_the_files_of_a_loaded_set()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "abc"), ("GRD00001.BIN", "grid"));

        var files = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true }, Ct)).TaskDataSet.Files;

        Assert.Equal(["GRD00001.BIN", "TLG00001.BIN"], files.Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(2, files.Count);
        Assert.True(files.Contains("tlg00001.bin"));
        Assert.False(files.Contains("TLG00002.BIN"));
        Assert.Null(files.Find("TLG00002.BIN"));
        var file = files.Find("Tlg00001.Bin");
        Assert.NotNull(file);
        Assert.Equal("TLG00001.BIN", file.Name);
        Assert.Equal(3, file.Length);
        Assert.True(file.IsAvailable);
        Assert.Null(file.UnavailableReason);
    }

    [Fact]
    public async Task Files_read_from_a_folder_show_their_current_size()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "abc"));
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal(3, set.Files.Find("TLG00001.BIN")!.Length);
        File.AppendAllText(Path.Combine(folder, "TLG00001.BIN"), "de");
        Assert.Equal(5, set.Files.Find("TLG00001.BIN")!.Length);
    }

    [Fact]
    public void A_found_file_describes_the_file_as_it_was()
    {
        var set = NewSet();
        set.Files.Set("TLG00001.BIN", [1, 2, 3]);
        var before = set.Files.Find("TLG00001.BIN")!;

        set.Files.Set("TLG00001.BIN", [1]);

        Assert.Equal(3, before.Length);
        Assert.Equal(1, set.Files.Find("TLG00001.BIN")!.Length);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Reads_a_file_by_name_ignoring_case(bool zip, bool detach)
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "timelog"));
        var path = folder;
        if (zip)
        {
            path = Path.Combine(_root, "set.zip");
            ZipFile.CreateFromDirectory(folder, path);
        }

        var set = (await TaskDataSet.LoadAsync(path, new LoadOptions { Detach = detach }, Ct)).TaskDataSet;

        Assert.Equal("timelog", await ReadAsync(set, "tlg00001.bin"));
    }

    [Fact]
    public async Task Reading_an_unknown_or_unavailable_file_fails()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 100)));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true, MaxSetSize = 10 }, Ct)).TaskDataSet;

        _ = await Assert.ThrowsAsync<FileNotFoundException>(() => set.Files.OpenReadAsync("TLG00002.BIN", Ct));
        var file = Assert.Single(set.Files);
        Assert.False(file.IsAvailable);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => set.Files.OpenReadAsync("TLG00001.BIN", Ct));
        Assert.Contains(file.UnavailableReason!, ex.Message, StringComparison.Ordinal);
    }

    // ---- Adding and replacing ---------------------------------------------------------------

    [Theory]
    [InlineData("folder")]
    [InlineData("set.zip")]
    public async Task Added_files_are_saved_from_memory_streams_and_files(string target)
    {
        var external = Path.Combine(_root, "external.bin");
        File.WriteAllText(external, "from file");
        var set = NewSet();

        set.Files.Set("TLG00001.BIN", Encoding.UTF8.GetBytes("from array"));
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes("from stream")))
        {
            await set.Files.SetAsync("TLG00002.BIN", stream, Ct);
        }

        set.Files.SetFromFile("TLG00003.BIN", external);
        Assert.Equal(["TLG00001.BIN", "TLG00002.BIN", "TLG00003.BIN"], set.Files.Select(f => f.Name));
        Assert.Equal([10L, 11L, 9L], set.Files.Select(f => f.Length));
        Assert.Equal("from stream", await ReadAsync(set, "TLG00002.BIN"));

        var path = Path.Combine(_root, target);
        var result = await set.SaveAsync(path, cancellationToken: Ct);
        var loaded = (await TaskDataSet.LoadAsync(path, new LoadOptions { Detach = true }, Ct)).TaskDataSet;

        Assert.Empty(result.Diagnostics);
        Assert.Equal("from array", await ReadAsync(loaded, "TLG00001.BIN"));
        Assert.Equal("from stream", await ReadAsync(loaded, "TLG00002.BIN"));
        Assert.Equal("from file", await ReadAsync(loaded, "TLG00003.BIN"));
    }

    [Fact]
    public async Task Replaced_file_keeps_its_name_and_is_written_back()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("tlg00001.bin", "old"), ("TLG00002.BIN", "other"));
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        set.Files.Set("TLG00001.BIN", Encoding.UTF8.GetBytes("new"));
        var result = await set.SaveAsync(cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(["tlg00001.bin", "TLG00002.BIN"], set.Files.Select(f => f.Name));
        Assert.Equal(["TASKDATA.XML", "TLG00002.BIN", "tlg00001.bin"], FileNames(folder));
        Assert.Equal("new", File.ReadAllText(Path.Combine(folder, "tlg00001.bin")));
        Assert.Equal("other", File.ReadAllText(Path.Combine(folder, "TLG00002.BIN")));
    }

    [Fact]
    public async Task Giving_an_unavailable_file_new_content_makes_it_available()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 100)));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true, MaxSetSize = 10 }, Ct)).TaskDataSet;

        set.Files.Set("TLG00001.BIN", Encoding.UTF8.GetBytes("small"));
        var result = await set.SaveAsync(new SaveOptions { Strict = true }, Ct);

        Assert.Empty(result.Diagnostics);
        Assert.True(Assert.Single(set.Files).IsAvailable);
        Assert.Equal("small", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Theory]
    [InlineData("TASKDATA.XML")]
    [InlineData("taskdata.xml")]
    [InlineData("DATA/TLG00001.BIN")]
    [InlineData("DATA\\TLG00001.BIN")]
    [InlineData("CON.BIN")]
    [InlineData("TLG00001.BIN.")]
    [InlineData("")]
    [InlineData("..")]
    [InlineData(".TLG00001.BIN.tmp-0123456789abcdef0123456789abcdef")]
    public void Unusable_names_are_refused(string name)
    {
        var set = NewSet();

        var ex = Assert.Throws<ArgumentException>(() => set.Files.Set(name, [1]));

        Assert.Equal("name", ex.ParamName);
        Assert.Empty(set.Files);
    }

    [Fact]
    public async Task The_name_of_the_loaded_xml_file_is_refused()
    {
        var path = Path.Combine(_root, "export.xml");
        File.WriteAllText(path, MinimalXml);
        var set = (await TaskDataSet.LoadAsync(path, cancellationToken: Ct)).TaskDataSet;

        _ = Assert.Throws<ArgumentException>(() => set.Files.Set("EXPORT.XML", [1]));
        set.Files.Set("OTHER.XML", [1]);
    }

    [Fact]
    public async Task Stream_over_the_size_limit_leaves_the_set_unchanged()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "old"));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { MaxSetSize = 10 }, Ct)).TaskDataSet;

        using var stream = new MemoryStream(new byte[11]);
        var ex = await Assert.ThrowsAsync<IsoXmlLimitExceededException>(() => set.Files.SetAsync("TLG00001.BIN", stream, Ct));

        Assert.Equal("LoadOptions.MaxSetSize", ex.LimitName);
        Assert.Equal("old", await ReadAsync(set, "TLG00001.BIN"));
    }

    [Fact]
    public void Missing_file_path_is_refused()
    {
        var set = NewSet();

        _ = Assert.Throws<FileNotFoundException>(() => set.Files.SetFromFile("TLG00001.BIN", Path.Combine(_root, "missing.bin")));
        Assert.Empty(set.Files);
    }

    [Fact]
    public async Task Xml_only_save_counts_added_files_as_left_out()
    {
        var set = NewSet();
        set.Files.Set("TLG00001.BIN", [1]);

        var result = await set.SaveAsync(Path.Combine(_root, "only.xml"), cancellationToken: Ct);

        Assert.Equal("ISOX5010", Assert.Single(result.Diagnostics).Code);
    }

    // ---- Removing ---------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Removed_file_is_deleted_when_saving_back_to_the_folder(bool detach)
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log"), ("readme.txt", "keep"));
        File.WriteAllText(Path.Combine(_root, "beside.txt"), "outside");
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = detach }, Ct)).TaskDataSet;

        Assert.True(set.Files.Remove("tlg00001.bin"));
        Assert.False(set.Files.Remove("tlg00001.bin"));
        var result = await set.SaveAsync(folder, cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(["TASKDATA.XML", "readme.txt"], FileNames(folder));
        Assert.Equal(["readme.txt"], (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet.Files.Select(f => f.Name));
    }

    [Fact]
    public async Task Removed_file_is_left_out_of_a_new_save_without_a_diagnostic()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 1_000)), ("TLG00002.BIN", "log"));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true, MaxSetSize = 500 }, Ct)).TaskDataSet;

        Assert.True(set.Files.Remove("TLG00001.BIN"));
        var target = Path.Combine(_root, "copy.zip");
        var result = await set.SaveAsync(target, new SaveOptions { Strict = true }, Ct);

        Assert.Empty(result.Diagnostics);
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(["TASKDATA.XML", "TLG00002.BIN"], archive.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Removed_unavailable_file_is_deleted_instead_of_kept()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 100)));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true, MaxSetSize = 10 }, Ct)).TaskDataSet;

        Assert.Equal("ISOX5011", Assert.Single((await set.SaveAsync(cancellationToken: Ct)).Diagnostics).Code);
        Assert.True(set.Files.Remove("TLG00001.BIN"));
        var result = await set.SaveAsync(cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(["TASKDATA.XML"], FileNames(folder));
    }

    [Fact]
    public async Task Removed_file_is_left_out_of_the_own_zip_and_other_entries_are_kept()
    {
        var zip = Path.Combine(_root, "set.zip");
        var folder = Folder(("DATA/TASKDATA.XML", MinimalXml), ("DATA/TLG00001.BIN", "log"), ("DATA/TLG00002.BIN", "log 2"), ("readme.txt", "keep"));
        ZipFile.CreateFromDirectory(folder, zip);
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        Assert.True(set.Files.Remove("TLG00001.BIN"));
        set.Files.Set("TLG00003.BIN", Encoding.UTF8.GetBytes("added"));
        var result = await set.SaveAsync(cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(
            ["DATA/TASKDATA.XML", "DATA/TLG00002.BIN", "DATA/TLG00003.BIN", "readme.txt"],
            archive.Entries.Select(e => e.FullName.Replace('\\', '/')).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Removing_and_setting_again_replaces_the_file_under_its_name()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "old"));
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        Assert.True(set.Files.Remove("TLG00001.BIN"));
        set.Files.Set("tlg00001.bin", Encoding.UTF8.GetBytes("new"));
        await set.SaveAsync(cancellationToken: Ct);

        Assert.Equal("TLG00001.BIN", Assert.Single(set.Files).Name);
        Assert.Equal(["TASKDATA.XML", "TLG00001.BIN"], FileNames(folder));
        Assert.Equal("new", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Fact]
    public async Task File_that_cannot_be_deleted_is_reported()
    {
        if (!IsWindows)
        {
            return;
        }

        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log"));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        Assert.True(set.Files.Remove("TLG00001.BIN"));

        SaveResult result;
        using (new FileStream(Path.Combine(folder, "TLG00001.BIN"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = await set.SaveAsync(cancellationToken: Ct);
        }

        Assert.Contains("TLG00001.BIN", Assert.Single(result.Diagnostics, d => d.Code == "ISOX5012").Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task File_added_and_saved_back_is_deleted_when_removed_later(bool detach)
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = detach }, Ct)).TaskDataSet;

        set.Files.Set("NEW.BIN", [1]);
        await set.SaveAsync(cancellationToken: Ct);
        Assert.True(set.Files.Remove("NEW.BIN"));
        await set.SaveAsync(cancellationToken: Ct);

        Assert.Equal(["TASKDATA.XML"], FileNames(folder));
    }

    [Fact]
    public async Task File_added_and_saved_back_is_left_out_of_the_own_zip_when_removed_later()
    {
        var zip = Path.Combine(_root, "set.zip");
        ZipFile.CreateFromDirectory(Folder(("TASKDATA.XML", MinimalXml)), zip);
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        set.Files.Set("NEW.BIN", [1]);
        await set.SaveAsync(cancellationToken: Ct);
        Assert.Equal([1], await ReadBytesAsync(set, "NEW.BIN"));
        Assert.True(set.Files.Remove("NEW.BIN"));
        await set.SaveAsync(cancellationToken: Ct);

        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(["TASKDATA.XML"], archive.Entries.Select(e => e.FullName));
    }

    [Fact]
    public async Task File_written_by_others_after_a_removal_is_not_deleted_by_the_next_save()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "old"));
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        Assert.True(set.Files.Remove("TLG00001.BIN"));
        await set.SaveAsync(cancellationToken: Ct);
        File.WriteAllText(Path.Combine(folder, "TLG00001.BIN"), "written by a terminal");
        await set.SaveAsync(cancellationToken: Ct);

        Assert.Equal("written by a terminal", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Saved_changes_are_not_written_again()
    {
        var source = new RecordingSource(new Dictionary<string, byte[]> { ["TASKDATA.XML"] = Encoding.UTF8.GetBytes(MinimalXml) });
        var set = (await TaskDataSet.LoadAsync(source, new LoadOptions { Detach = true }, Ct)).TaskDataSet;

        set.Files.Set("TLG00001.BIN", [1]);
        await set.SaveAsync(cancellationToken: Ct);
        source.Created.Clear();
        await set.SaveAsync(cancellationToken: Ct);

        Assert.Equal(["TASKDATA.XML"], source.Created);
        Assert.Equal([1], await ReadBytesAsync(set, "TLG00001.BIN"));
    }

    [Fact]
    public async Task Detached_set_is_saved_back_after_its_folder_was_deleted()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log"));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        Directory.Delete(folder, recursive: true);

        await set.SaveAsync(cancellationToken: Ct);

        Assert.Equal(["TASKDATA.XML", "TLG00001.BIN"], FileNames(folder));
    }

    [Fact]
    public async Task File_set_from_a_file_of_the_own_folder_survives_removing_that_file()
    {
        var folder = Folder(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log"));
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        set.Files.SetFromFile("TLG00002.BIN", Path.Combine(folder, "TLG00001.BIN"));
        Assert.True(set.Files.Remove("TLG00001.BIN"));
        await set.SaveAsync(cancellationToken: Ct);
        await set.SaveAsync(cancellationToken: Ct);

        Assert.Equal(["TASKDATA.XML", "TLG00002.BIN"], FileNames(folder));
        Assert.Equal("log", await ReadAsync(set, "TLG00002.BIN"));
    }

    // ---- Updatable sources ------------------------------------------------------------------

    [Fact]
    public async Task Saving_back_writes_only_what_changed()
    {
        var source = new RecordingSource(new Dictionary<string, byte[]>
        {
            ["TASKDATA.XML"] = Encoding.UTF8.GetBytes(MinimalXml),
            ["TLG00001.BIN"] = [1],
            ["TLG00002.BIN"] = [2],
            ["TLG00003.BIN"] = [3],
        });
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;

        set.Files.Set("TLG00002.BIN", [20]);
        Assert.True(set.Files.Remove("TLG00003.BIN"));
        set.Files.Set("TLG00004.BIN", [4]);
        var result = await set.SaveAsync(cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(["TLG00002.BIN", "TLG00004.BIN", "TASKDATA.XML"], source.Created);
        Assert.Equal(["TLG00003.BIN"], source.Deleted);
        Assert.Equal(["TASKDATA.XML", "TLG00001.BIN", "TLG00002.BIN", "TLG00004.BIN"], source.Files.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal([20], source.Files["TLG00002.BIN"]);
    }

    [Fact]
    public async Task Set_loaded_from_a_store_is_updated_in_it()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("DATA/TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        store.SetFile("DATA/TLG00001.BIN", [1]);
        store.SetFile("readme.txt", [9]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        Assert.True(set.Files.Remove("TLG00001.BIN"));
        set.Files.Set("TLG00002.BIN", [2]);
        await set.SaveAsync(store, cancellationToken: Ct);

        Assert.Equal(["DATA/TASKDATA.XML", "DATA/TLG00002.BIN", "readme.txt"], store.Paths.OrderBy(p => p, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Store_update_takes_effect_on_commit_only()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("A.BIN", [1]);
        store.SetFile("B.BIN", [2]);

        await using (var discarded = await store.BeginUpdateAsync(Ct))
        {
            await discarded.DeleteAsync("A.BIN", Ct);
            await WriteAsync(discarded, "C.BIN", [3]);
        }

        Assert.Equal(["A.BIN", "B.BIN"], store.Paths.OrderBy(p => p, StringComparer.Ordinal));

        await using (var update = await store.BeginUpdateAsync(Ct))
        {
            await update.DeleteAsync("A.BIN", Ct);
            await WriteAsync(update, "B.BIN", [20]);
            await WriteAsync(update, "C.BIN", [3]);
            await update.CommitAsync(Ct);
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => update.CommitAsync(Ct).AsTask());
        }

        Assert.Equal(["B.BIN", "C.BIN"], store.Paths.OrderBy(p => p, StringComparer.Ordinal));
        Assert.Equal([20], store.GetFile("B.BIN"));
    }

    [Fact]
    public async Task Failed_save_into_a_store_discards_its_pending_files()
    {
        var store = new MemoryTaskDataStore();
        await WriteAsync(store, "CALLER.BIN", [1]);
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);

        _ = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => set.SaveAsync(store, new SaveOptions { Strict = true }, Ct));
        await store.CommitAsync(Ct);

        Assert.Empty(store.Paths);
    }

    [Fact]
    public async Task Failed_update_of_the_own_store_leaves_its_pending_files_alone()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        await WriteAsync(store, "CALLER.BIN", [1]);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => set.SaveAsync(store, cancellationToken: new CancellationToken(canceled: true)));
        await store.CommitAsync(Ct);

        Assert.Equal(["CALLER.BIN"], store.Paths);
    }

    // ---- Helpers ----------------------------------------------------------------------------

    private static TaskDataSet NewSet()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Test";
        set.TaskData.ManagementSoftwareVersion = "1";
        return set;
    }

    private string Folder(params (string Path, string Content)[] files)
    {
        var folder = Path.Combine(_root, "set-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        foreach (var (path, content) in files)
        {
            var full = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }

        return folder;
    }

    private static string[] FileNames(string folder) =>
        Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static async Task<string> ReadAsync(TaskDataSet set, string name)
    {
        using var stream = await set.Files.OpenReadAsync(name, Ct);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private static async Task<byte[]> ReadBytesAsync(TaskDataSet set, string name)
    {
        using var stream = await set.Files.OpenReadAsync(name, Ct);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, 81920, Ct);
        return buffer.ToArray();
    }

    private static async Task WriteAsync(ITaskDataUpdate target, string path, byte[] content)
    {
        using var stream = await target.CreateAsync(path, Ct);
        using var input = new MemoryStream(content);
        await input.CopyToAsync(stream, 81920, Ct);
    }

    private static async Task WriteAsync(MemoryTaskDataStore target, string path, byte[] content)
    {
        using var stream = await target.CreateAsync(path, Ct);
        using var input = new MemoryStream(content);
        await input.CopyToAsync(stream, 81920, Ct);
    }

    /// <summary>A custom source that can be updated, and records what an update writes and deletes.</summary>
    private sealed class RecordingSource(Dictionary<string, byte[]> files) : IUpdatableTaskDataSource
    {
        public Dictionary<string, byte[]> Files { get; } = files;

        public List<string> Created { get; } = [];

        public List<string> Deleted { get; } = [];

        public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default) =>
            new(Files.Select(f => new TaskDataFile(f.Key, f.Value.Length)).ToList());

        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
            new(new MemoryStream(Files[path]));

        public ValueTask<ITaskDataUpdate> BeginUpdateAsync(CancellationToken cancellationToken = default) => new(new Update(this));

        private sealed class Update(RecordingSource source) : ITaskDataUpdate
        {
            private readonly Dictionary<string, MemoryStream> _created = [];
            private readonly List<string> _deleted = [];

            public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default)
            {
                source.Created.Add(path);
                var stream = new MemoryStream();
                _created[path] = stream;
                return new(stream);
            }

            public ValueTask DeleteAsync(string path, CancellationToken cancellationToken = default)
            {
                source.Deleted.Add(path);
                _deleted.Add(path);
                return default;
            }

            public ValueTask CommitAsync(CancellationToken cancellationToken = default)
            {
                foreach (var path in _deleted)
                {
                    _ = source.Files.Remove(path);
                }

                foreach (var created in _created)
                {
                    source.Files[created.Key] = created.Value.ToArray();
                }

                return default;
            }

            public ValueTask DisposeAsync() => default;
        }
    }
}
