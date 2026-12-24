using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Loading and saving whole task data sets: folders, zip files, streams and memory.</summary>
public sealed class TaskDataSetTests : IDisposable
{
    private const string MinimalXml =
        """<?xml version="1.0" encoding="UTF-8"?><ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><CTR A="CTR1" B="Miller" /></ISO11783_TaskData>""";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "isoxml-tests-" + Guid.NewGuid().ToString("N"));

    public TaskDataSetTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static System.Threading.CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- Round trips ------------------------------------------------------------------------

    [Fact]
    public async Task New_set_saved_to_folder_loads_again()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Test";
        set.TaskData.ManagementSoftwareVersion = "1";
        set.TaskData.Customers.Add(new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" });

        var folder = Path.Combine(_root, "out");
        var saved = await set.SaveAsync(folder, cancellationToken: Ct);
        var loaded = await TaskDataSet.LoadAsync(folder, cancellationToken: Ct);

        Assert.Empty(saved.Diagnostics);
        Assert.Empty(loaded.Diagnostics);
        Assert.Equal("Miller", Assert.Single(loaded.TaskDataSet.TaskData.Customers).LastName);
        Assert.Equal(IsoDataTransferOrigin.Fmis, loaded.TaskDataSet.TaskData.DataTransferOrigin);
        Assert.Equal(["TASKDATA.XML"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Other_files_are_copied_from_folder_to_zip_and_back()
    {
        var source = Path.Combine(_root, "src");
        WriteFile(source, "TASKDATA.XML", MinimalXml);
        WriteFile(source, "TLG00001.BIN", "binary");
        WriteFile(source, "GRD00001.BIN", "grid");

        var zip = Path.Combine(_root, "set.zip");
        var loaded = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;
        await loaded.SaveAsync(zip, cancellationToken: Ct);

        using (var archive = ZipFile.OpenRead(zip))
        {
            Assert.Equal(
                ["GRD00001.BIN", "TASKDATA.XML", "TLG00001.BIN"],
                archive.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
        }

        var fromZip = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;
        var target = Path.Combine(_root, "copy");
        await fromZip.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("grid", File.ReadAllText(Path.Combine(target, "GRD00001.BIN")));
        Assert.Equal("Miller", Assert.Single(fromZip.TaskData.Customers).LastName);
    }

    [Fact]
    public async Task Memory_store_round_trip()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        store.SetFile("TLG00001.BIN", [1, 2, 3]);

        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal([1, 2, 3], target.GetFile("TLG00001.BIN"));
        Assert.Contains("Miller", Encoding.UTF8.GetString(target.GetFile("TASKDATA.XML")), StringComparison.Ordinal);
    }

    // ---- Finding TASKDATA.XML ---------------------------------------------------------------

    [Fact]
    public async Task Nested_taskdata_in_zip_with_backslash_names_is_found_and_saved_at_root()
    {
        var zip = Path.Combine(_root, "nested.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            AddEntry(archive, "TASKDATA\\taskdata.xml", MinimalXml);
            AddEntry(archive, "TASKDATA\\TLG00001.BIN", "binary");
            AddEntry(archive, "readme.txt", "not part of the set");
        }

        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;
        var target = Path.Combine(_root, "flat");
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal(
            ["TASKDATA.XML", "TLG00001.BIN"],
            Directory.GetFiles(target).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Shallowest_taskdata_wins_and_nested_set_is_left_out()
    {
        var source = Path.Combine(_root, "multi");
        WriteFile(source, "TASKDATA.XML", MinimalXml);
        WriteFile(source, "TLG00001.BIN", "mine");
        WriteFile(source, "other/TASKDATA.XML", MinimalXml);
        WriteFile(source, "other/TLG00001.BIN", "theirs");

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);

        Assert.Equal(["ISOX5002", "ISOX5003"], result.Diagnostics.Select(d => d.Code));
        Assert.Equal(["TLG00001.BIN"], result.TaskDataSet.Files.Select(f => f.Name));
    }

    [Fact]
    public async Task Source_without_taskdata_throws()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TLG00001.BIN", [1]);

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(store, cancellationToken: Ct));

        Assert.Equal("The task data source contains no TASKDATA.XML.", ex.Message);
    }

    [Fact]
    public async Task Zip_without_taskdata_names_the_zip_archive()
    {
        var zip = Path.Combine(_root, "other.zip");
        File.WriteAllBytes(zip, CreateZip(("TLG00001.BIN", "x")));

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(zip, cancellationToken: Ct));

        Assert.Equal("The zip archive contains no TASKDATA.XML.", ex.Message);
    }

    [Fact]
    public async Task Folder_without_taskdata_names_the_folder()
    {
        WriteFile(_root, "TLG00001.BIN", "x");

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(_root, cancellationToken: Ct));

        Assert.Equal($"The folder '{Path.GetFullPath(_root)}' contains no TASKDATA.XML.", ex.Message);
    }

    [Fact]
    public async Task Data_that_cannot_be_decompressed_is_damaged()
    {
        // A stream that is not a zip archive: the message must not speak of one.
        var garbage = new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        using var stream = new System.IO.Compression.GZipStream(garbage, System.IO.Compression.CompressionMode.Decompress);

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(stream, cancellationToken: Ct));

        Assert.EndsWith(" is damaged: its data cannot be decompressed, or does not match its stated size or checksum.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_stream_is_a_format_error()
    {
        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(new MemoryStream(), cancellationToken: Ct));

        Assert.Equal("The data is empty; there is nothing to load.", ex.Message);
    }

    [Fact]
    public async Task A_stream_at_its_end_is_an_argument_error()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(MinimalXml));
        stream.Position = stream.Length;

        _ = await Assert.ThrowsAsync<ArgumentException>(() => TaskDataSet.LoadAsync(stream, cancellationToken: Ct));
    }

    [Theory]
    [InlineData("TASKDATA.XML")]
    [InlineData("farm.zip")]
    public async Task An_empty_file_is_a_format_error(string name)
    {
        WriteFile(_root, name, string.Empty);
        var path = Path.Combine(_root, name);

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(path, cancellationToken: Ct));

        Assert.Equal($"'{Path.GetFullPath(path)}' is empty.", ex.Message);
    }

    [Fact]
    public async Task An_empty_taskdata_in_a_zip_is_a_format_error()
    {
        var zip = Path.Combine(_root, "empty-taskdata.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", string.Empty)));

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(zip, cancellationToken: Ct));

        Assert.Equal("The file is empty.", ex.Message);
        Assert.Equal("TASKDATA.XML", ex.Location?.FilePath);
    }

    // ---- Streams ----------------------------------------------------------------------------

    [Fact]
    public async Task Closed_source_stream_fails_on_save_with_a_clear_message()
    {
        var stream = new MemoryStream(CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "binary")));
        var set = (await TaskDataSet.LoadAsync(stream, cancellationToken: Ct)).TaskDataSet;
        stream.Dispose();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => set.SaveZipAsync(new MemoryStream(), cancellationToken: Ct));
        Assert.Contains("Detach", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detached_set_survives_closing_the_source_stream()
    {
        var stream = new MemoryStream(CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "binary")));
        var set = (await TaskDataSet.LoadAsync(stream, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        stream.Dispose();

        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("binary", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Saving_into_the_source_stream_throws()
    {
        using var stream = new MemoryStream();
        var zip = CreateZip(("TASKDATA.XML", MinimalXml));
        stream.Write(zip, 0, zip.Length);
        stream.Position = 0;
        var set = (await TaskDataSet.LoadAsync(stream, cancellationToken: Ct)).TaskDataSet;

        await Assert.ThrowsAsync<ArgumentException>(() => set.SaveZipAsync(stream, cancellationToken: Ct));
    }

    [Fact]
    public async Task Plain_xml_from_a_non_seekable_stream_is_loaded()
    {
        using var stream = new NonSeekableStream(Encoding.UTF8.GetBytes(MinimalXml));

        var result = await TaskDataSet.LoadAsync(stream, cancellationToken: Ct);

        Assert.Equal("Miller", Assert.Single(result.TaskDataSet.TaskData.Customers).LastName);
    }

    [Fact]
    public async Task A_non_seekable_stream_over_the_limit_is_named_as_data()
    {
        using var stream = new NonSeekableStream(Encoding.UTF8.GetBytes(MinimalXml));

        var ex = await Assert.ThrowsAsync<IsoXmlLimitExceededException>(
            () => TaskDataSet.LoadAsync(stream, new LoadOptions { MaxSetSize = 10 }, Ct));

        Assert.Equal("The data is larger than the limit of 10 bytes (LoadOptions.MaxSetSize).", ex.Message);
    }

    [Fact]
    public async Task Saved_zip_stream_is_left_open_and_loadable()
    {
        var set = (await TaskDataSet.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(MinimalXml)), cancellationToken: Ct)).TaskDataSet;
        using var output = new MemoryStream();

        await set.SaveZipAsync(output, cancellationToken: Ct);
        output.Position = 0;
        var again = await TaskDataSet.LoadAsync(output, cancellationToken: Ct);

        Assert.Equal("Miller", Assert.Single(again.TaskDataSet.TaskData.Customers).LastName);
    }

    // ---- Overwriting ------------------------------------------------------------------------

    [Fact]
    public async Task Existing_folder_needs_overwrite()
    {
        var source = Path.Combine(_root, "source");
        WriteFile(source, "TASKDATA.XML", MinimalXml);
        var target = Path.Combine(_root, "existing");
        WriteFile(target, "TASKDATA.XML", MinimalXml);
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;
        set.TaskData.Customers[0].LastName = "Changed";

        await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(target, cancellationToken: Ct));
        Assert.Equal(MinimalXml, File.ReadAllText(Path.Combine(target, "TASKDATA.XML")));
        await set.SaveAsync(target, new SaveOptions { Overwrite = true }, Ct);

        Assert.Contains("Changed", File.ReadAllText(Path.Combine(target, "TASKDATA.XML")), StringComparison.Ordinal);
        Assert.Equal(2, Directory.GetDirectories(_root).Length);
    }

    [Fact]
    public async Task Folder_without_taskdata_is_never_replaced()
    {
        var target = Path.Combine(_root, "documents");
        WriteFile(target, "important.docx", "keep me");
        var set = (await TaskDataSet.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(MinimalXml)), cancellationToken: Ct)).TaskDataSet;

        await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(target, new SaveOptions { Overwrite = true }, Ct));

        Assert.Equal("keep me", File.ReadAllText(Path.Combine(target, "important.docx")));
    }

    [Fact]
    public async Task Saving_over_its_own_folder_keeps_other_files_readable()
    {
        var folder = Path.Combine(_root, "self");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "binary");
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("binary", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Strict_save_with_errors_writes_nothing()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis); // manufacturer and version missing
        var target = Path.Combine(_root, "strict");

        await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => set.SaveAsync(target, new SaveOptions { Strict = true }, Ct));

        Assert.False(Directory.Exists(target));
        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    // ---- Encodings and limits ---------------------------------------------------------------

    [Fact]
    public async Task Invalid_utf8_is_not_guessed_but_replaced_and_reported_on_every_save()
    {
        var bytes = Latin1(WithCustomerName("Müller \u0080"));

        var result = await LoadBytesAsync(bytes);
        var saved = await result.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);
        var strict = new MemoryTaskDataStore();
        await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => result.TaskDataSet.SaveAsync(strict, new SaveOptions { Strict = true }, Ct));

        Assert.Equal("M�ller �", result.TaskDataSet.TaskData.Customers[0].LastName);
        var error = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX5006", error.Code);
        Assert.Contains("in 2 place(s), the first at byte " + Array.IndexOf(bytes, (byte)0xFC), error.Message, StringComparison.Ordinal);
        Assert.Equal("ISOX5006", Assert.Single(saved.Diagnostics).Code);
        Assert.Empty(strict.Paths);
    }

    [Theory]
    [InlineData("C0 80")]       // overlong form
    [InlineData("ED A0 80")]    // surrogate
    [InlineData("F4 90 80 80")] // above U+10FFFF
    [InlineData("E2 82")]       // cut off
    [InlineData("80")]          // stray continuation byte
    public async Task Invalid_utf8_sequences_are_detected(string hex)
    {
        var result = await LoadBytesAsync(WithCustomerNameBytes(hex));

        Assert.Equal("ISOX5006", Assert.Single(result.Diagnostics).Code);
    }

    [Theory]
    [InlineData("F0 9F 98 80")] // four bytes
    [InlineData("E2 82 AC")]    // euro sign
    [InlineData("EF BF BD")]    // U+FFFD itself
    public async Task Valid_utf8_sequences_are_accepted(string hex)
    {
        var result = await LoadBytesAsync(WithCustomerNameBytes(hex));

        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task Encoding_option_reads_undeclared_8_bit_text()
    {
        var bytes = WindowsLatin2Bytes(WithCustomerName("Łódź"));

        var result = await LoadBytesAsync(bytes, new LoadOptions { Encoding = WindowsLatin2 });

        Assert.Equal("Łódź", result.TaskDataSet.TaskData.Customers[0].LastName);
        Assert.Equal("ISOX5001", Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public async Task Encoding_option_overrides_a_false_utf8_declaration()
    {
        var bytes = WindowsLatin2Bytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + WithCustomerName("Łódź"));

        var result = await LoadBytesAsync(bytes, new LoadOptions { Encoding = WindowsLatin2 });

        Assert.Equal("Łódź", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task Declared_code_page_is_read_when_it_is_the_given_encoding()
    {
        var bytes = WindowsLatin2Bytes("<?xml version=\"1.0\" encoding=\"windows-1250\"?>" + WithCustomerName("Łódź"));

        var result = await LoadBytesAsync(bytes, new LoadOptions { Encoding = WindowsLatin2 });

        Assert.Equal("Łódź", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task Encoding_option_leaves_valid_utf8_and_declared_encodings_alone()
    {
        var options = new LoadOptions { Encoding = WindowsLatin2 };

        var utf8 = await LoadBytesAsync(Encoding.UTF8.GetBytes(WithCustomerName("Müller")), options);
        var declared = await LoadBytesAsync(Latin1("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>" + WithCustomerName("Müller")), options);

        Assert.Equal("Müller", utf8.TaskDataSet.TaskData.Customers[0].LastName);
        Assert.Empty(utf8.Diagnostics);
        Assert.Equal("Müller", declared.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task Damaged_utf8_read_with_the_option_is_read_as_asked_and_warned_about()
    {
        var bytes = Encoding.UTF8.GetBytes(WithCustomerName("Müller X"));
        bytes[Array.IndexOf(bytes, (byte)'X')] = 0xFF;

        var result = await LoadBytesAsync(bytes, new LoadOptions { Encoding = WindowsLatin2 });

        Assert.Equal("MĂĽller ˙", result.TaskDataSet.TaskData.Customers[0].LastName);
        Assert.Equal(["ISOX5001", "ISOX5007"], result.Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public async Task Declared_iso_8859_15_is_decoded()
    {
        var bytes = Latin1("<?xml version=\"1.0\" encoding=\"ISO-8859-15\"?><ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"FMIS\" ManagementSoftwareVersion=\"1.0\" DataTransferOrigin=\"1\"><CTR A=\"CTR1\" B=\"¤\" /></ISO11783_TaskData>");

        var result = await LoadBytesAsync(bytes);

        Assert.Equal("€", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task Utf8_with_bom_is_not_reported()
    {
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(Encoding.UTF8.GetBytes(WithCustomerName("Müller"))).ToArray();

        var result = await LoadBytesAsync(bytes);

        Assert.Empty(result.Diagnostics);
        Assert.Equal("Müller", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Theory]
    [InlineData(255, true)] // with the root, 256 levels
    [InlineData(256, false)]
    [InlineData(200_000, false)]
    public async Task Taskdata_nested_too_deep_throws(int levels, bool isRead)
    {
        var xml = MinimalXml.With("</ISO11783_TaskData>", TestText.Nested(levels) + "</ISO11783_TaskData>");

        if (isRead)
        {
            var set = (await LoadBytesAsync(Encoding.UTF8.GetBytes(xml))).TaskDataSet;
            Assert.Equal(levels, Assert.Single(set.TaskData.GetUnknownElements()).DescendantsAndSelf().Count());
            return;
        }

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => LoadBytesAsync(Encoding.UTF8.GetBytes(xml)));

        Assert.Contains("more than 256 levels deep", ex.Message, StringComparison.Ordinal);
        Assert.NotNull(ex.Location?.Line);
    }

    [Fact]
    public async Task Too_large_taskdata_throws()
    {
        var ex = await Assert.ThrowsAsync<IsoXmlLimitExceededException>(
            () => TaskDataSet.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(MinimalXml)), new LoadOptions { MaxXmlFileSize = 100 }, Ct));

        Assert.Equal("LoadOptions.MaxXmlFileSize", ex.LimitName);
        Assert.Equal(100, ex.Limit);
        Assert.IsAssignableFrom<IsoXmlException>(ex);
    }

    [Fact]
    public async Task Strict_load_throws_on_errors()
    {
        var xml = WithCustomerName(null);

        var ex = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => TaskDataSet.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(xml)), new LoadOptions { Strict = true }, Ct));

        Assert.Contains(ex.Diagnostics, d => d.Code == "ISOX1005");
    }

    // ---- Regressions found in review --------------------------------------------------------

    [Fact]
    public async Task Failed_zip_commit_leaves_no_temporary_file()
    {
        Assert.SkipUnless(FileSystemTraits.LocksOpenFiles, "The file system does not lock an open file, so the commit cannot fail this way");
        var zip = Path.Combine(_root, "locked.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml)));
        var set = (await TaskDataSet.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(MinimalXml)), cancellationToken: Ct)).TaskDataSet;

        using (new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => set.SaveAsync(zip, new SaveOptions { Overwrite = true }, Ct));
        }

        Assert.Equal(["locked.zip"], Directory.GetFiles(_root).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Single_file_path_is_matched_ignoring_case()
    {
        Assert.SkipUnless(FileSystemTraits.IgnoresCase, "The file system is case-sensitive");
        var folder = Path.Combine(_root, "case");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);

        var result = await TaskDataSet.LoadAsync(Path.Combine(folder, "taskdata.xml"), cancellationToken: Ct);

        Assert.Equal("Miller", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task Utf16_declaration_on_8_bit_text_is_ignored()
    {
        var xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?>" + WithCustomerName("Müller");

        var result = await LoadBytesAsync(Encoding.UTF8.GetBytes(xml));

        Assert.Equal("Müller", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task Huge_declared_sizes_load_lazily_and_fail_cleanly_on_save()
    {
        var set = (await TaskDataSet.LoadAsync(new LyingSource(Encoding.UTF8.GetBytes(MinimalXml)), cancellationToken: Ct)).TaskDataSet;

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct));
        Assert.Contains("shorter than it declares", ex.Message, StringComparison.Ordinal);
    }

    // ---- Decisions after review: which files belong to a set ---------------------------------

    [Fact]
    public async Task Subfolders_are_reported_and_not_part_of_the_set()
    {
        var folder = Path.Combine(_root, "withsub");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "vendor/DATA.DAT", "vendor");

        var result = await TaskDataSet.LoadAsync(folder, cancellationToken: Ct);

        Assert.Equal("ISOX5003", Assert.Single(result.Diagnostics).Code);
        Assert.Empty(result.TaskDataSet.Files.Select(f => f.Name));
    }

    [Fact]
    public async Task Overwrite_never_deletes_subfolders()
    {
        var folder = Path.Combine(_root, "nestedsets");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "other/TASKDATA.XML", MinimalXml);
        WriteFile(folder, "other/TLG00001.BIN", "kept");
        var set = (await LoadBytesAsync(Encoding.UTF8.GetBytes(WithCustomerName("Saved")))).TaskDataSet;

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.Contains("Saved", File.ReadAllText(Path.Combine(folder, "TASKDATA.XML")), StringComparison.Ordinal);
        Assert.Equal(MinimalXml, File.ReadAllText(Path.Combine(folder, "other", "TASKDATA.XML")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(folder, "other", "TLG00001.BIN")));
    }

    [Fact]
    public async Task Overwrite_never_replaces_a_folder_with_unrelated_files()
    {
        var downloads = Path.Combine(_root, "downloads");
        WriteFile(downloads, "TASKDATA.XML", MinimalXml);
        WriteFile(downloads, "holiday.jpg", "photo");
        var set = (await LoadBytesAsync(Encoding.UTF8.GetBytes(MinimalXml))).TaskDataSet;

        await set.SaveAsync(downloads, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal("photo", File.ReadAllText(Path.Combine(downloads, "holiday.jpg")));
    }

    [Fact]
    public async Task Saving_over_another_set_removes_its_stale_isoxml_files_only()
    {
        var source = Path.Combine(_root, "newset");
        WriteFile(source, "TASKDATA.XML", MinimalXml);
        WriteFile(source, "TLG00001.BIN", "new log");
        var target = Path.Combine(_root, "oldset");
        WriteFile(target, "TASKDATA.XML", MinimalXml);
        WriteFile(target, "TLG00001.BIN", "old log");
        WriteFile(target, "TLG00002.BIN", "stale log");
        WriteFile(target, "GRD00001.BIN", "stale grid");
        WriteFile(target, "notes.txt", "kept");
        WriteFile(target, "LONGERNAME.BIN", "kept, not an ISOXML file name");
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(target, new SaveOptions { Overwrite = true }, Ct);

        var names = Directory.GetFiles(target).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal);
        Assert.Equal(["LONGERNAME.BIN", "TASKDATA.XML", "TLG00001.BIN", "notes.txt"], names);
        Assert.Equal("new log", File.ReadAllText(Path.Combine(target, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Leftover_file_that_cannot_be_removed_is_reported()
    {
        if (!IsWindows)
        {
            return;
        }

        var target = Path.Combine(_root, "locked");
        WriteFile(target, "TASKDATA.XML", MinimalXml);
        WriteFile(target, "TLG00002.BIN", "old log");
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);

        SaveResult result;
        using (new FileStream(Path.Combine(target, "TLG00002.BIN"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = await set.SaveAsync(target, new SaveOptions { Overwrite = true }, Ct);
        }

        var diagnostic = Assert.Single(result.Diagnostics, d => d.Code == "ISOX5012");
        Assert.Contains("TLG00002.BIN", diagnostic.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(target, "TLG00002.BIN")));
    }

    [Fact]
    public async Task Saving_over_another_set_reuses_a_name_that_differs_in_case()
    {
        var target = Path.Combine(_root, "lowercase");
        WriteFile(target, "taskdata.xml", MinimalXml);
        var set = (await LoadBytesAsync(Encoding.UTF8.GetBytes(WithCustomerName("Saved")))).TaskDataSet;

        await set.SaveAsync(target, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal(["taskdata.xml"], Directory.GetFiles(target).Select(Path.GetFileName));
        Assert.Contains("Saved", File.ReadAllText(Path.Combine(target, "taskdata.xml")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_folder_save_leaves_the_previous_set_intact()
    {
        var target = Path.Combine(_root, "intact");
        WriteFile(target, "TASKDATA.XML", MinimalXml);
        WriteFile(target, "TLG00001.BIN", "old log");
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(WithCustomerName("New")));
        store.SetFile("TLG00001.BIN", new byte[10_000]);
        var set = (await TaskDataSet.LoadAsync(store, new LoadOptions { MaxSetSize = 5_000 }, Ct)).TaskDataSet;

        // TASKDATA.XML is written first; the log file then exceeds the size limit.
        await Assert.ThrowsAsync<IsoXmlLimitExceededException>(() => set.SaveAsync(target, new SaveOptions { Overwrite = true }, Ct));

        Assert.Equal(["TASKDATA.XML", "TLG00001.BIN"], Directory.GetFiles(target).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal("old log", File.ReadAllText(Path.Combine(target, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Saving_over_the_own_folder_removes_nothing()
    {
        var folder = Path.Combine(_root, "ownkeeps");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;
        WriteFile(folder, "TLG00009.BIN", "written by someone else after loading");

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.True(File.Exists(Path.Combine(folder, "TLG00009.BIN")));
    }

    [Fact]
    public async Task Own_folder_whose_taskdata_was_deleted_is_still_updated()
    {
        var folder = Path.Combine(_root, "deletedtaskdata");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "log");
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        File.Delete(Path.Combine(folder, "TASKDATA.XML"));

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.True(File.Exists(Path.Combine(folder, "TASKDATA.XML")));
        Assert.Equal("log", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Single_taskdata_brings_no_unreferenced_files_and_says_so()
    {
        var folder = Path.Combine(_root, "mixed");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "not referenced");
        WriteFile(folder, "GRD00001.BIN", "not referenced");

        var result = await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct);

        Assert.Empty(result.TaskDataSet.Files.Select(f => f.Name));
        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX5008", warning.Code);
        Assert.StartsWith("2 file(s) next to", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Single_taskdata_alone_in_its_folder_gives_no_warning()
    {
        var folder = Path.Combine(_root, "alone");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);

        var result = await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task Xml_file_with_another_name_is_loaded_and_saved_back()
    {
        Assert.SkipUnless(FileSystemTraits.IgnoresCase, "The file system is case-sensitive");
        var folder = Path.Combine(_root, "export");
        WriteFile(folder, "Farm.xml", MinimalXml);
        WriteFile(folder, "notes.txt", "next to it");

        var loaded = await TaskDataSet.LoadAsync(Path.Combine(folder, "farm.xml"), cancellationToken: Ct);
        loaded.TaskDataSet.TaskData.ManagementSoftwareManufacturer = "Saved";
        var saved = await loaded.TaskDataSet.SaveAsync(Path.Combine(folder, "farm.xml"), cancellationToken: Ct);

        Assert.Equal("ISOX5008", Assert.Single(loaded.Diagnostics).Code);
        Assert.Contains("1 file(s)", loaded.Diagnostics[0].Message, StringComparison.Ordinal);
        Assert.Empty(saved.Diagnostics);
        Assert.Equal(["Farm.xml", "notes.txt"], Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Contains("Saved", File.ReadAllText(Path.Combine(folder, "Farm.xml")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Folder_of_an_xml_file_with_another_name_is_not_the_own_folder()
    {
        var folder = Path.Combine(_root, "exportfolder");
        WriteFile(folder, "farm.xml", MinimalXml);
        var set = (await TaskDataSet.LoadAsync(Path.Combine(folder, "farm.xml"), cancellationToken: Ct)).TaskDataSet;

        await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct));

        Assert.Equal(["farm.xml"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task File_that_is_neither_zip_nor_xml_is_refused()
    {
        var folder = Path.Combine(_root, "other");
        WriteFile(folder, "farm.txt", MinimalXml);

        await Assert.ThrowsAsync<ArgumentException>(() => TaskDataSet.LoadAsync(Path.Combine(folder, "farm.txt"), cancellationToken: Ct));
    }

    [Fact]
    public async Task Leftover_temporary_folders_are_ignored()
    {
        WriteFile(_root, ".set.tmp-0123456789abcdef0123456789abcdef.old/TASKDATA.XML", WithCustomerName("Stale"));
        WriteFile(_root, "set/TASKDATA.XML", MinimalXml);

        var result = await TaskDataSet.LoadAsync(_root, cancellationToken: Ct);

        Assert.Equal("Miller", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    // ---- Decisions after review: size limits count real bytes --------------------------------

    [Fact]
    public async Task Zip_entry_longer_than_declared_fails_the_save()
    {
        var zip = Path.Combine(_root, "lying.zip");
        File.WriteAllBytes(zip, LieAboutSize(CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 5000))), "TLG00001.BIN", 10));
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.SaveAsync(Path.Combine(_root, "out"), cancellationToken: Ct));

        // Which check finds it depends on the runtime: the library's length check (.NET Framework, .NET 10.0.15 and
        // earlier), the zip reader's own check (.NET 11.0.0), or the library's checksum check where the reader stops at
        // the declared size (.NET 10.0.16). The save wraps each with its hint.
        Assert.IsType<IsoXmlFormatException>(ex.InnerException);
        Assert.StartsWith("'TLG00001.BIN' ", ex.Message, StringComparison.Ordinal);
        Assert.Contains("damaged", ex.Message, StringComparison.Ordinal);
        Assert.Contains("LoadOptions.Detach = true", ex.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_root, "out")));
    }

    [Fact]
    public async Task Detach_over_budget_marks_the_file_unavailable()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        store.SetFile("TLG00001.BIN", new byte[10_000]);
        var options = new LoadOptions { Detach = true, MaxSetSize = 5_000 };

        var loaded = await TaskDataSet.LoadAsync(store, options, Ct);
        var target = new MemoryTaskDataStore();
        var saved = await loaded.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("ISOX5004", Assert.Single(loaded.Diagnostics).Code);
        Assert.Equal("ISOX5004", Assert.Single(saved.Diagnostics).Code);
        Assert.Equal(["TASKDATA.XML"], target.Paths);
    }

    [Fact]
    public async Task Large_lazy_set_is_not_refused_at_load()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        store.SetFile("TLG00001.BIN", new byte[10_000]);

        var result = await TaskDataSet.LoadAsync(store, new LoadOptions { MaxSetSize = 5_000 }, Ct);

        Assert.Empty(result.Diagnostics);
        await Assert.ThrowsAsync<IsoXmlLimitExceededException>(() => result.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct));
    }

    // ---- Decisions after review: targets, encodings, stream positions ------------------------

    [Fact]
    public async Task Unused_targets_leave_nothing_behind()
    {
        await new DirectoryTaskDataTarget(Path.Combine(_root, "unused")).DisposeAsync();
        await new ZipTaskDataTarget(Path.Combine(_root, "unused.zip")).DisposeAsync();

        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public async Task Other_code_pages_are_refused()
    {
        var bytes = Latin1("<?xml version=\"1.0\" encoding=\"windows-1250\"?>" + WithCustomerName("Nowak"));

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => LoadBytesAsync(bytes));

        Assert.Contains("Convert it to UTF-8, or set LoadOptions.Encoding", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Zip_is_loaded_from_the_current_stream_position()
    {
        using var stream = new MemoryStream();
        stream.Write([1, 2, 3, 4, 5], 0, 5);
        var zip = CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "binary"));
        stream.Write(zip, 0, zip.Length);
        stream.Position = 5;

        var set = (await TaskDataSet.LoadAsync(stream, cancellationToken: Ct)).TaskDataSet;
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("binary", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Stream_at_its_end_gives_a_hint()
    {
        using var stream = new MemoryStream();
        var zip = CreateZip(("TASKDATA.XML", MinimalXml));
        stream.Write(zip, 0, zip.Length);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => TaskDataSet.LoadAsync(stream, cancellationToken: Ct));

        Assert.Contains("Position = 0", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_a_nested_zip_over_itself_keeps_the_set_usable()
    {
        var zip = Path.Combine(_root, "nested-self.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA/TASKDATA.XML", MinimalXml), ("TASKDATA/TLG00001.BIN", "binary")));
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(zip, new SaveOptions { Overwrite = true }, Ct);
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("binary", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    // ---- Regressions found in the second review ---------------------------------------------

    [Fact]
    public async Task Zip_saved_into_a_stream_at_an_offset_loads_back_from_there()
    {
        var set = (await TaskDataSet.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(MinimalXml)), cancellationToken: Ct)).TaskDataSet;
        using var stream = new MemoryStream();
        stream.Write([1, 2, 3, 4, 5], 0, 5);

        await set.SaveZipAsync(stream, cancellationToken: Ct);
        stream.Position = 5;
        var again = await TaskDataSet.LoadAsync(stream, cancellationToken: Ct);

        Assert.Equal("Miller", again.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task Unreadable_subfolder_does_not_prevent_loading()
    {
        if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
        {
            return;
        }

        var folder = Path.Combine(_root, "usb");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        var locked = Path.Combine(folder, "System Volume Information");
        Directory.CreateDirectory(locked);
        RunIcacls(locked, "/deny", "*S-1-1-0:(OI)(CI)(RX)");
        try
        {
            var result = await TaskDataSet.LoadAsync(folder, cancellationToken: Ct);

            Assert.Equal("Miller", result.TaskDataSet.TaskData.Customers[0].LastName);
        }
        finally
        {
            RunIcacls(locked, "/remove:d", "*S-1-1-0");
        }
    }

    [Fact]
    public async Task Detach_rejects_only_the_file_over_the_budget()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        store.SetFile("A.BIN", new byte[200_000]);
        store.SetFile("B.BIN", new byte[10]);

        var result = await TaskDataSet.LoadAsync(store, new LoadOptions { Detach = true, MaxSetSize = 100_000 }, Ct);

        var unavailable = Assert.Single(result.Diagnostics);
        Assert.Contains("'A.BIN'", unavailable.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task File_names_that_differ_only_in_case_are_reported_and_saved_once()
    {
        var zip = Path.Combine(_root, "case.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "first"), ("tlg00001.bin", "second")));

        var result = await TaskDataSet.LoadAsync(zip, cancellationToken: Ct);
        var target = Path.Combine(_root, "case-out");
        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("ISOX5005", Assert.Single(result.Diagnostics).Code);
        Assert.Equal("first", File.ReadAllText(Path.Combine(target, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Single_taskdata_saved_over_its_folder_updates_it_in_place()
    {
        var folder = Path.Combine(_root, "single");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "timelog");
        WriteFile(folder, "holiday.jpg", "photo");
        var set = (await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct)).TaskDataSet;
        set.TaskData.Customers[0].LastName = "Updated";

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal("timelog", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
        Assert.Equal("photo", File.ReadAllText(Path.Combine(folder, "holiday.jpg")));
        Assert.Contains("Updated", File.ReadAllText(Path.Combine(folder, "TASKDATA.XML")), StringComparison.Ordinal);
        Assert.Equal(3, Directory.GetFiles(folder).Length);
    }

    // ---- Improvements from the second design review -----------------------------------------

#if NET
    [Fact]
    public async Task Compressed_zip_entry_longer_than_declared_fails_the_checksum()
    {
        var zip = Path.Combine(_root, "lying-deflate.zip");
        File.WriteAllBytes(zip, LieAboutSize(CreateZip(CompressionLevel.Optimal, ("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 5000))), "TLG00001.BIN", 10));
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct));
    }
#endif

    [Fact]
    public async Task Damaged_zip_is_a_format_error()
    {
        var zip = Path.Combine(_root, "damaged.zip");
        File.WriteAllBytes(zip, [0x50, 0x4B, 3, 4, .. new byte[100]]);

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(zip, cancellationToken: Ct));

        Assert.Equal("The zip archive is damaged: its list of entries cannot be read.", ex.Message);
    }

    [Fact]
    public async Task Saving_to_an_xml_path_writes_only_the_xml()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var path = Path.Combine(_root, "export", "farm.xml");

        var result = await set.SaveAsync(path, cancellationToken: Ct);

        Assert.DoesNotContain(result.Diagnostics, d => d.Code == "ISOX5010");
        Assert.Equal(["farm.xml"], Directory.GetFileSystemEntries(Path.Combine(_root, "export")).Select(Path.GetFileName));
        Assert.Equal(set.TaskData.VersionMajor, (await TaskDataSet.LoadAsync(new MemoryStream(File.ReadAllBytes(path)), cancellationToken: Ct)).TaskDataSet.TaskData.VersionMajor);
    }

    [Fact]
    public async Task Existing_xml_file_needs_overwrite()
    {
        var path = Path.Combine(_root, "TASKDATA.XML");
        File.WriteAllText(path, "old");
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);

        await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(path, cancellationToken: Ct));
        Assert.Equal("old", File.ReadAllText(path));

        await set.SaveAsync(path, new SaveOptions { Overwrite = true }, Ct);
        Assert.NotEqual("old", File.ReadAllText(path));
    }

    [Fact]
    public async Task Folder_named_like_an_xml_file_is_not_replaced()
    {
        var path = Path.Combine(_root, "odd.xml");
        WriteFile(path, "TASKDATA.XML", MinimalXml);
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);

        await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(path, new SaveOptions { Overwrite = true }, Ct));

        Assert.Equal(MinimalXml, File.ReadAllText(Path.Combine(path, "TASKDATA.XML")));
    }

    [Fact]
    public async Task Xml_save_reports_the_files_it_leaves_out()
    {
        var set = (await TaskDataSet.LoadAsync(new MemoryStream(CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log"), ("GRD00001.BIN", "grid"))), new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        var path = Path.Combine(_root, "only.xml");

        var result = await set.SaveAsync(path, cancellationToken: Ct);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX5010", diagnostic.Code);
        Assert.Contains("2 file(s)", diagnostic.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => set.SaveAsync(path, new SaveOptions { Overwrite = true, Strict = true }, Ct));
        using var stream = new MemoryStream();
        Assert.Equal("ISOX5010", Assert.Single((await set.SaveXmlAsync(stream, cancellationToken: Ct)).Diagnostics).Code);
    }

    [Fact]
    public async Task Own_taskdata_saved_by_its_path_leaves_nothing_out()
    {
        var folder = Path.Combine(_root, "ownxml");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "log");
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;
        set.TaskData.ManagementSoftwareManufacturer = "Saved";

        var result = await set.SaveAsync(Path.Combine(folder, "TASKDATA.XML"), new SaveOptions { Overwrite = true }, Ct);

        Assert.DoesNotContain(result.Diagnostics, d => d.Code == "ISOX5010");
        Assert.Contains("Saved", File.ReadAllText(Path.Combine(folder, "TASKDATA.XML")), StringComparison.Ordinal);
        Assert.Equal("log", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Leftover_temporary_file_does_not_make_a_folder_unusable()
    {
        var folder = Path.Combine(_root, "crashed");
        WriteFile(folder, ".TASKDATA.XML.tmp-0123456789abcdef0123456789abcdef", "unfinished");
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);

        await set.SaveAsync(folder, cancellationToken: Ct);

        Assert.True(File.Exists(Path.Combine(folder, "TASKDATA.XML")));
    }

    [Fact]
    public async Task Saving_xml_into_the_source_stream_throws()
    {
        var stream = new MemoryStream(CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log")));
        var set = (await TaskDataSet.LoadAsync(stream, cancellationToken: Ct)).TaskDataSet;

        await Assert.ThrowsAsync<ArgumentException>(() => set.SaveXmlAsync(stream, cancellationToken: Ct));
    }

    [Fact]
    public async Task Detached_set_saved_to_its_own_taskdata_restores_missing_files()
    {
        var folder = Path.Combine(_root, "ownxmldetached");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "log");
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        File.Delete(Path.Combine(folder, "TLG00001.BIN"));

        var result = await set.SaveAsync(Path.Combine(folder, "TASKDATA.XML"), new SaveOptions { Overwrite = true, Strict = true }, Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal("log", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Own_folder_reached_through_a_junction_is_updated_in_place()
    {
        if (!IsWindows)
        {
            return;
        }

        var real = Path.Combine(_root, "real");
        WriteFile(real, "TASKDATA.XML", MinimalXml);
        WriteFile(real, "TLG00001.BIN", new string('x', 10_000));
        var junction = Path.Combine(_root, "junction");
        Assert.Equal(0, RunProcess("cmd", $"/c mklink /J \"{junction}\" \"{real}\""));
        var set = (await TaskDataSet.LoadAsync(junction, new LoadOptions { Detach = true, MaxSetSize = 5_000 }, Ct)).TaskDataSet;

        await set.SaveAsync(real, new SaveOptions { Overwrite = true }, Ct);

        // The log file is unavailable to the set, but it is not removed from its own folder.
        Assert.Equal(10_000, new FileInfo(Path.Combine(real, "TLG00001.BIN")).Length);
        Directory.Delete(junction);
    }

    [Fact]
    public async Task Folder_differing_only_in_case_is_not_the_own_folder_on_a_case_sensitive_file_system()
    {
        var parent = Path.Combine(_root, "casesensitive");
        Directory.CreateDirectory(parent);
        if (!IsWindows || RunProcess("fsutil", $"file setCaseSensitiveInfo \"{parent}\" enable") != 0)
        {
            return;
        }

        var own = Path.Combine(parent, "SET");
        WriteFile(own, "TASKDATA.XML", MinimalXml);
        WriteFile(own, "TLG00001.BIN", "log");
        var other = Path.Combine(parent, "set");
        WriteFile(other, "README.txt", "unrelated");
        var set = (await TaskDataSet.LoadAsync(own, cancellationToken: Ct)).TaskDataSet;

        await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(other, new SaveOptions { Overwrite = true }, Ct));
        Assert.Equal(["README.txt"], Directory.GetFiles(other).Select(Path.GetFileName));

        // The own TASKDATA.XML named in another case is written under its own name, not as a second file.
        RunProcess("fsutil", $"file setCaseSensitiveInfo \"{own}\" enable");
        await set.SaveAsync(Path.Combine(own, "taskdata.xml"), new SaveOptions { Overwrite = true }, Ct);
        Assert.Equal(["TASKDATA.XML", "TLG00001.BIN"], Directory.GetFiles(own).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Save_without_a_location_updates_a_set_found_below_the_load_folder()
    {
        var stick = Path.Combine(_root, "stick");
        WriteFile(stick, "photo.jpg", "kept");
        WriteFile(stick, "TASKDATA/TASKDATA.XML", MinimalXml);
        WriteFile(stick, "TASKDATA/TLG00001.BIN", "log");
        var set = (await TaskDataSet.LoadAsync(stick, cancellationToken: Ct)).TaskDataSet;
        set.TaskData.ManagementSoftwareManufacturer = "Saved";

        await set.SaveAsync(cancellationToken: Ct);

        Assert.Contains("Saved", File.ReadAllText(Path.Combine(stick, "TASKDATA", "TASKDATA.XML")), StringComparison.Ordinal);
        Assert.Equal("log", File.ReadAllText(Path.Combine(stick, "TASKDATA", "TLG00001.BIN")));
        Assert.Equal(["photo.jpg"], Directory.GetFiles(stick).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Saving_to_the_load_folder_above_the_set_names_where_it_lies()
    {
        var stick = Path.Combine(_root, "stick2");
        WriteFile(stick, "TASKDATA/TASKDATA.XML", MinimalXml);
        var set = (await TaskDataSet.LoadAsync(stick, cancellationToken: Ct)).TaskDataSet;

        var ex = await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(stick, new SaveOptions { Overwrite = true }, Ct));

        Assert.Contains("SaveAsync()", ex.Message, StringComparison.Ordinal);
        Assert.Contains(Path.Combine(stick, "TASKDATA"), ex.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(stick));
    }

    [Fact]
    public async Task Save_without_a_location_writes_back_to_a_zip_an_xml_file_and_a_store()
    {
        var zip = Path.Combine(_root, "back.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log")));
        var fromZip = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;
        fromZip.TaskData.ManagementSoftwareManufacturer = "Zip";
        await fromZip.SaveAsync(cancellationToken: Ct);
        using (var archive = ZipFile.OpenRead(zip))
        {
            using var reader = new StreamReader(archive.GetEntry("TASKDATA.XML")!.Open());
            Assert.Contains("Zip", reader.ReadToEnd(), StringComparison.Ordinal);
            Assert.NotNull(archive.GetEntry("TLG00001.BIN"));
        }

        var xml = Path.Combine(_root, "back", "farm.xml");
        WriteFile(Path.Combine(_root, "back"), "farm.xml", MinimalXml);
        var fromXml = (await TaskDataSet.LoadAsync(xml, cancellationToken: Ct)).TaskDataSet;
        fromXml.TaskData.ManagementSoftwareManufacturer = "Xml";
        await fromXml.SaveAsync(cancellationToken: Ct);
        Assert.Contains("Xml", File.ReadAllText(xml), StringComparison.Ordinal);

        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        var fromStore = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        fromStore.TaskData.ManagementSoftwareManufacturer = "Store";
        await fromStore.SaveAsync(cancellationToken: Ct);
        Assert.Contains("Store", Encoding.UTF8.GetString(store.GetFile("TASKDATA.XML")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_without_a_location_needs_a_source_other_than_a_stream()
    {
        var created = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        await Assert.ThrowsAsync<InvalidOperationException>(() => created.SaveAsync(cancellationToken: Ct));

        var fromXmlStream = (await TaskDataSet.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(MinimalXml)), cancellationToken: Ct)).TaskDataSet;
        await Assert.ThrowsAsync<InvalidOperationException>(() => fromXmlStream.SaveAsync(cancellationToken: Ct));

        var fromZipStream = (await TaskDataSet.LoadAsync(new MemoryStream(CreateZip(("TASKDATA.XML", MinimalXml))), cancellationToken: Ct)).TaskDataSet;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => fromZipStream.SaveAsync(cancellationToken: Ct));
        Assert.Contains("SaveZipAsync", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_zip_is_reported_as_a_zip_without_taskdata()
    {
        var empty = CreateZip();
        var zip = Path.Combine(_root, "empty.zip");
        File.WriteAllBytes(zip, empty);

        var fromStream = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(new MemoryStream(empty), cancellationToken: Ct));
        var fromFile = await Assert.ThrowsAsync<IsoXmlFormatException>(() => TaskDataSet.LoadAsync(zip, cancellationToken: Ct));

        Assert.Contains("TASKDATA.XML", fromStream.Message, StringComparison.Ordinal);
        Assert.Contains("TASKDATA.XML", fromFile.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("well-formed", fromFile.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Own_zip_named_in_another_case_is_saved_back_on_a_case_insensitive_file_system()
    {
        var zip = Path.Combine(_root, "own.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), ("other/photo.jpg", "kept")));
        var set = (await TaskDataSet.LoadAsync(zip, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        if (!File.Exists(Path.Combine(_root, "OWN.ZIP")))
        {
            return;
        }

        await set.SaveAsync(Path.Combine(_root, "OWN.ZIP"), cancellationToken: Ct);

        using var archive = ZipFile.OpenRead(zip);
        Assert.NotNull(archive.GetEntry("other/photo.jpg"));
    }

    [Fact]
    public async Task Zip_differing_only_in_case_is_not_the_own_zip_on_a_case_sensitive_file_system()
    {
        var folder = Path.Combine(_root, "casesensitivezip");
        Directory.CreateDirectory(folder);
        if (!IsWindows || RunProcess("fsutil", $"file setCaseSensitiveInfo \"{folder}\" enable") != 0)
        {
            return;
        }

        File.WriteAllBytes(Path.Combine(folder, "a.zip"), CreateZip(("TASKDATA.XML", MinimalXml)));
        File.WriteAllText(Path.Combine(folder, "A.zip"), "unrelated");
        var set = (await TaskDataSet.LoadAsync(Path.Combine(folder, "a.zip"), cancellationToken: Ct)).TaskDataSet;

        await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(Path.Combine(folder, "A.zip"), cancellationToken: Ct));
        await using (var target = new ZipTaskDataTarget(Path.Combine(folder, "A.zip")))
        {
            await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(target, cancellationToken: Ct));
        }

        Assert.Equal("unrelated", File.ReadAllText(Path.Combine(folder, "A.zip")));
    }

    [Fact]
    public async Task Own_zip_reached_through_a_junction_keeps_its_other_entries()
    {
        if (!IsWindows)
        {
            return;
        }

        var real = Path.Combine(_root, "realzip");
        Directory.CreateDirectory(real);
        File.WriteAllBytes(Path.Combine(real, "set.zip"), CreateZip(("TASKDATA.XML", MinimalXml), ("other/photo.jpg", "kept")));
        var junction = Path.Combine(_root, "zipjunction");
        Assert.Equal(0, RunProcess("cmd", $"/c mklink /J \"{junction}\" \"{real}\""));
        var set = (await TaskDataSet.LoadAsync(Path.Combine(real, "set.zip"), new LoadOptions { Detach = true }, Ct)).TaskDataSet;

        await set.SaveAsync(Path.Combine(junction, "set.zip"), cancellationToken: Ct);

        using (var archive = ZipFile.OpenRead(Path.Combine(real, "set.zip")))
        {
            Assert.NotNull(archive.GetEntry("other/photo.jpg"));
        }

        Directory.Delete(junction);
    }

    [Fact]
    public async Task Taskdata_xml_saved_into_the_load_folder_above_the_set_is_refused()
    {
        var stick = Path.Combine(_root, "stick3");
        WriteFile(stick, "TASKDATA/TASKDATA.XML", MinimalXml);
        var set = (await TaskDataSet.LoadAsync(stick, cancellationToken: Ct)).TaskDataSet;

        var ex = await Assert.ThrowsAsync<IOException>(() => set.SaveAsync(Path.Combine(stick, "TASKDATA.XML"), cancellationToken: Ct));

        Assert.Contains("SaveAsync()", ex.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(stick));

        // Another XML name there is an export, not a second set.
        await set.SaveAsync(Path.Combine(stick, "export.xml"), cancellationToken: Ct);
        Assert.True(File.Exists(Path.Combine(stick, "export.xml")));
    }

    [Fact]
    public async Task Xml_saved_into_a_stream_replaces_longer_content()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        using var stream = new MemoryStream();
        stream.Write(new byte[100_000], 0, 100_000);
        stream.Position = 0;

        await set.SaveXmlAsync(stream, cancellationToken: Ct);

        Assert.Equal(stream.Position, stream.Length);
        stream.Position = 0;
        Assert.Equal(IsoVersion.V4, (await TaskDataSet.LoadAsync(stream, cancellationToken: Ct)).TaskDataSet.TaskData.VersionMajor);
    }

    [Fact]
    public async Task Folder_file_that_grew_after_loading_is_saved_in_full()
    {
        var folder = Path.Combine(_root, "growing");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "short");
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;
        WriteFile(folder, "TLG00001.BIN", "much longer than before");

        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("much longer than before", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Unavailable_file_is_not_deleted_when_saving_over_the_source()
    {
        var folder = Path.Combine(_root, "budget");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", new string('x', 10_000));
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true, MaxSetSize = 5_000 }, Ct)).TaskDataSet;

        var saved = await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal("ISOX5011", Assert.Single(saved.Diagnostics).Code);
        Assert.Equal(10_000, new FileInfo(Path.Combine(folder, "TLG00001.BIN")).Length);
    }

    [Fact]
    public async Task Detached_set_saved_over_its_folder_stays_detached()
    {
        var folder = Path.Combine(_root, "detached");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "timelog");
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true }, Ct)).TaskDataSet;

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);
        Directory.Delete(folder, recursive: true);
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("timelog", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Source_without_lengths_loads_detaches_and_saves()
    {
        var source = new UnknownLengthSource(new()
        {
            ["TASKDATA.XML"] = Encoding.UTF8.GetBytes(MinimalXml),
            ["TLG00001.BIN"] = Encoding.UTF8.GetBytes("timelog"),
        });

        var lazy = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var detached = await TaskDataSet.LoadAsync(source, new LoadOptions { Detach = true }, Ct);
        var target = new MemoryTaskDataStore();
        await lazy.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Empty(detached.Diagnostics);
        Assert.Equal("timelog", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Folder_file_may_grow_after_saving_over_the_folder()
    {
        var folder = Path.Combine(_root, "regrow");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "short");
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);
        WriteFile(folder, "TLG00001.BIN", "much longer than before");
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("much longer than before", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Empty_existing_folder_needs_no_overwrite()
    {
        var folder = Path.Combine(_root, "picked");
        Directory.CreateDirectory(folder);
        var set = (await LoadBytesAsync(Encoding.UTF8.GetBytes(MinimalXml))).TaskDataSet;

        await set.SaveAsync(folder, cancellationToken: Ct);

        Assert.True(File.Exists(Path.Combine(folder, "TASKDATA.XML")));
    }

    // ---- Saving over the own source updates it; regressions from the third review -----------

    [Fact]
    public async Task Trailing_slash_on_the_load_path_still_finds_the_own_folder()
    {
        var folder = Path.Combine(_root, "slash");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", new string('x', 10_000));
        var set = (await TaskDataSet.LoadAsync(folder + Path.DirectorySeparatorChar, new LoadOptions { Detach = true, MaxSetSize = 5_000 }, Ct)).TaskDataSet;

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal(10_000, new FileInfo(Path.Combine(folder, "TLG00001.BIN")).Length);
    }

    [Fact]
    public async Task Own_folder_is_the_one_holding_taskdata()
    {
        var root = Path.Combine(_root, "outer");
        WriteFile(root, "TASKDATA/TASKDATA.XML", MinimalXml);
        WriteFile(root, "TASKDATA/TLG00001.BIN", new string('x', 10_000));
        var set = (await TaskDataSet.LoadAsync(root, new LoadOptions { Detach = true, MaxSetSize = 5_000 }, Ct)).TaskDataSet;

        await set.SaveAsync(Path.Combine(root, "TASKDATA"), new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal(10_000, new FileInfo(Path.Combine(root, "TASKDATA", "TLG00001.BIN")).Length);
    }

    [Fact]
    public async Task Own_source_needs_no_overwrite()
    {
        var folder = Path.Combine(_root, "own");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        var fromFolder = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;
        await fromFolder.SaveAsync(folder, cancellationToken: Ct);
        await fromFolder.SaveAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct);
        await using (var target = new DirectoryTaskDataTarget(folder))
        {
            await fromFolder.SaveAsync(target, cancellationToken: Ct);
        }

        var zip = Path.Combine(_root, "own.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "log")));
        var fromZip = (await TaskDataSet.LoadAsync(zip, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        await fromZip.SaveAsync(zip, cancellationToken: Ct);
        await using (var target = new ZipTaskDataTarget(zip))
        {
            await fromZip.SaveAsync(target, cancellationToken: Ct);
        }

        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(["TASKDATA.XML", "TLG00001.BIN"], archive.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Detached_set_restores_files_missing_from_its_folder()
    {
        var folder = Path.Combine(_root, "restore");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "timelog");
        var set = (await TaskDataSet.LoadAsync(folder, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        File.Delete(Path.Combine(folder, "TLG00001.BIN"));

        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal("timelog", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
        Assert.Equal(2, Directory.GetFileSystemEntries(folder).Length);
    }

    [Fact]
    public async Task Built_in_folder_target_over_the_own_folder_updates_it_in_place()
    {
        var folder = Path.Combine(_root, "viatarget");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "timelog");
        var set = (await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct)).TaskDataSet;

        await using (var target = new DirectoryTaskDataTarget(folder + Path.DirectorySeparatorChar, overwrite: true))
        {
            await set.SaveAsync(target, cancellationToken: Ct);
        }

        Assert.Equal("timelog", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Saving_a_zip_over_itself_keeps_every_entry_and_the_layout()
    {
        var zip = Path.Combine(_root, "keep.zip");
        File.WriteAllBytes(zip, CreateZip(
            ("DATA/TASKDATA.XML", MinimalXml), ("DATA/TLG00001.BIN", "first"), ("DATA/tlg00001.bin", "second"), ("DATA/other/notes.txt", "notes")));
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;
        set.TaskData.Customers[0].LastName = "Updated";

        await set.SaveAsync(zip, new SaveOptions { Overwrite = true }, Ct);

        using (var archive = ZipFile.OpenRead(zip))
        {
            Assert.Equal(
                ["DATA/TASKDATA.XML", "DATA/TLG00001.BIN", "DATA/other/notes.txt", "DATA/tlg00001.bin"],
                archive.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
        }

        var again = await TaskDataSet.LoadAsync(zip, cancellationToken: Ct);
        Assert.Equal("Updated", again.TaskDataSet.TaskData.Customers[0].LastName);
        var copy = new MemoryTaskDataStore();
        await set.SaveAsync(copy, cancellationToken: Ct);
        Assert.Equal("first", Encoding.UTF8.GetString(copy.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Zip_over_itself_keeps_an_oversized_entry_unchanged()
    {
        var zip = Path.Combine(_root, "budget.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 10_000))));
        var set = (await TaskDataSet.LoadAsync(zip, new LoadOptions { Detach = true, MaxSetSize = 5_000 }, Ct)).TaskDataSet;

        var saved = await set.SaveAsync(zip, new SaveOptions { Overwrite = true, Strict = true }, Ct);

        Assert.Equal("ISOX5011", Assert.Single(saved.Diagnostics).Code);
        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(10_000, archive.GetEntry("TLG00001.BIN")!.Length);
    }

    [Fact]
    public async Task Zip_over_itself_with_a_damaged_entry_stays_unchanged()
    {
        var zip = Path.Combine(_root, "damaged.zip");
        File.WriteAllBytes(zip, LieAboutSize(CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", new string('x', 1_000))), "TLG00001.BIN", 10));
        var before = File.ReadAllBytes(zip);
        var set = (await TaskDataSet.LoadAsync(zip, new LoadOptions { Detach = true }, Ct)).TaskDataSet;

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.SaveAsync(zip, new SaveOptions { Overwrite = true }, Ct));

        Assert.Contains("Files.Remove(\"TLG00001.BIN\")", ex.Message, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(zip));

        // Removing the damaged file lets the save go through, without it.
        Assert.True(set.Files.Remove("TLG00001.BIN"));
        var result = await set.SaveAsync(zip, cancellationToken: Ct);
        Assert.Empty(result.Diagnostics);
        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(["TASKDATA.XML"], archive.Entries.Select(e => e.FullName));
    }

    [Fact]
    public async Task Set_saved_into_its_own_store_keeps_the_layout_and_saves_again()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("DATA/TASKDATA.XML", Encoding.UTF8.GetBytes(MinimalXml));
        store.SetFile("DATA/TLG00001.BIN", Encoding.UTF8.GetBytes("timelog"));
        store.SetFile("readme.txt", Encoding.UTF8.GetBytes("keep"));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(store, cancellationToken: Ct);
        var copy = new MemoryTaskDataStore();
        await set.SaveAsync(copy, cancellationToken: Ct);

        Assert.Equal(["DATA/TASKDATA.XML", "DATA/TLG00001.BIN", "readme.txt"], store.Paths.OrderBy(p => p, StringComparer.Ordinal));
        Assert.Equal("timelog", Encoding.UTF8.GetString(copy.GetFile("TLG00001.BIN")));
    }

    [Fact]
    public async Task Failed_save_into_a_store_leaves_nothing_for_the_next_commit()
    {
        var store = new MemoryTaskDataStore();
        var lying = (await TaskDataSet.LoadAsync(new LyingSource(Encoding.UTF8.GetBytes(MinimalXml)), cancellationToken: Ct)).TaskDataSet;
        await Assert.ThrowsAsync<IsoXmlFormatException>(() => lying.SaveAsync(store, cancellationToken: Ct));

        await new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis).SaveAsync(store, cancellationToken: Ct);

        Assert.Equal(["TASKDATA.XML"], store.Paths);
    }

    [Fact]
    public async Task Zip_file_that_appears_during_a_save_is_not_replaced_without_overwrite()
    {
        var zip = Path.Combine(_root, "race.zip");
        await using var target = new ZipTaskDataTarget(zip);
        var output = await target.CreateAsync("TASKDATA.XML", Ct);
        output.Dispose();
        File.WriteAllText(zip, "precious");

        await Assert.ThrowsAsync<IOException>(async () => await target.CommitAsync(Ct));

        Assert.Equal("precious", File.ReadAllText(zip));
    }

    [Fact]
    public async Task Saving_into_a_longer_stream_cuts_off_the_old_content()
    {
        var set = (await LoadBytesAsync(Encoding.UTF8.GetBytes(MinimalXml))).TaskDataSet;
        using var stream = new MemoryStream();
        stream.Write(new byte[100_000], 0, 100_000);
        stream.Position = 0;

        await set.SaveZipAsync(stream, cancellationToken: Ct);
        Assert.Equal(stream.Position, stream.Length);
        stream.Position = 0;
        var again = await TaskDataSet.LoadAsync(stream, cancellationToken: Ct);

        Assert.Equal("Miller", again.TaskDataSet.TaskData.Customers[0].LastName);
    }

    [Fact]
    public async Task File_open_for_writing_by_another_program_can_be_read()
    {
        var folder = Path.Combine(_root, "recording");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "recording");
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        using (new FileStream(Path.Combine(folder, "TLG00001.BIN"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var target = new MemoryTaskDataStore();
            await set.SaveAsync(target, cancellationToken: Ct);

            Assert.Equal("recording", Encoding.UTF8.GetString(target.GetFile("TLG00001.BIN")));
        }
    }

    [Theory]
    [InlineData("E2 82")]
    [InlineData("C0 80")]
    [InlineData("ED A0 80")]
    [InlineData("F4 90 80 80")]
    [InlineData("F0 9F 98")]
    [InlineData("FF FE 80 E2")]
    public async Task Reported_count_matches_the_replacement_characters(string hex)
    {
        var result = await LoadBytesAsync(WithCustomerNameBytes(hex));

        var replaced = result.TaskDataSet.TaskData.Customers[0].LastName!.Count(c => c == '\uFFFD');
        Assert.Contains($"in {replaced} place(s)", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Utf32_is_refused_with_a_clear_message()
    {
        var bytes = new UTF32Encoding(bigEndian: false, byteOrderMark: true).GetPreamble().Concat(new UTF32Encoding().GetBytes(MinimalXml)).ToArray();

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => LoadBytesAsync(bytes));

        Assert.Contains("UTF-32", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stylesheet_instruction_is_not_taken_for_the_declaration()
    {
        var bytes = Encoding.UTF8.GetBytes("<?xml-stylesheet href=\"a.xsl\" encoding=\"x\"?>" + WithCustomerName("Müller"));

        var result = await LoadBytesAsync(bytes);

        Assert.Equal("Müller", result.TaskDataSet.TaskData.Customers[0].LastName);
    }

    // ---- Regressions from the review of the rewritten save ----------------------------------

    [Fact]
    public async Task Target_writing_into_the_source_stream_is_refused()
    {
        using var stream = new MemoryStream(CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "binary")));
        var set = (await TaskDataSet.LoadAsync(stream, cancellationToken: Ct)).TaskDataSet;
        var before = stream.ToArray();
        stream.Position = 0;

        await Assert.ThrowsAsync<ArgumentException>(() => set.SaveAsync(new ZipTaskDataTarget(stream), cancellationToken: Ct));

        Assert.Equal(before, stream.ToArray());
    }

    [Fact]
    public async Task Long_path_prefix_still_finds_the_own_folder()
    {
        if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
        {
            return;
        }

        var folder = Path.Combine(_root, "prefixed");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        WriteFile(folder, "TLG00001.BIN", "timelog");
        var set = (await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(@"\\?\" + folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal("timelog", File.ReadAllText(Path.Combine(folder, "TLG00001.BIN")));
    }

    [Fact]
    public async Task Taskdata_keeps_its_name_on_disk_when_loaded_with_another_spelling()
    {
        var folder = Path.Combine(_root, "spelling");
        WriteFile(folder, "TASKDATA.XML", MinimalXml);
        var path = Path.Combine(folder, "taskdata.xml");
        if (!File.Exists(path))
        {
            return; // case-sensitive file system
        }

        var set = (await TaskDataSet.LoadAsync(path, cancellationToken: Ct)).TaskDataSet;
        await set.SaveAsync(folder, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal(["TASKDATA.XML"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Detached_set_is_saved_to_its_zip_path_after_the_zip_was_deleted()
    {
        var zip = Path.Combine(_root, "gone.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), ("TLG00001.BIN", "binary")));
        var set = (await TaskDataSet.LoadAsync(zip, new LoadOptions { Detach = true }, Ct)).TaskDataSet;
        File.Delete(zip);

        await set.SaveAsync(zip, cancellationToken: Ct);

        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(2, archive.Entries.Count);
    }

    [Fact]
    public async Task Own_zip_with_another_extension_is_saved_over_as_a_zip()
    {
        var zip = Path.Combine(_root, "set.isoxml");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), ("notes.txt", "keep")));
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(zip, new SaveOptions { Overwrite = true }, Ct);

        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(["TASKDATA.XML", "notes.txt"], archive.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("CON.BIN")]
    [InlineData("x.")]
    [InlineData("a:b.BIN")]
    [InlineData(" ")]
    public async Task Unportable_file_names_are_unavailable_and_kept_in_the_own_zip(string name)
    {
        var zip = Path.Combine(_root, "names.zip");
        File.WriteAllBytes(zip, CreateZip(("TASKDATA.XML", MinimalXml), (name, "odd")));
        var loaded = await TaskDataSet.LoadAsync(zip, cancellationToken: Ct);
        var folder = Path.Combine(_root, "names-out");

        await loaded.TaskDataSet.SaveAsync(folder, cancellationToken: Ct);
        await loaded.TaskDataSet.SaveAsync(zip, new SaveOptions { Overwrite = true }, Ct);

        Assert.Equal("ISOX5004", Assert.Single(loaded.Diagnostics).Code);
        Assert.Equal(["TASKDATA.XML"], Directory.GetFiles(folder).Select(Path.GetFileName));
        using var archive = ZipFile.OpenRead(zip);
        Assert.Contains(archive.Entries, e => e.FullName == name);
    }

    // ---- Helpers ----------------------------------------------------------------------------

    /// <summary>A source that cannot tell file lengths in advance.</summary>
    private sealed class UnknownLengthSource(System.Collections.Generic.Dictionary<string, byte[]> files) : ITaskDataSource
    {
        public ValueTask<System.Collections.Generic.IReadOnlyList<TaskDataFile>> ListFilesAsync(System.Threading.CancellationToken cancellationToken = default) =>
            new(files.Keys.Select(path => new TaskDataFile(path, null)).ToList());

        public ValueTask<Stream> OpenReadAsync(string path, System.Threading.CancellationToken cancellationToken = default) =>
            new(new MemoryStream(files[path]));
    }

    /// <summary>
    /// Changes the uncompressed size an entry declares, in its local header and in the central directory,
    /// without changing its content. The entry must be stored without compression.
    /// </summary>
    private static byte[] LieAboutSize(byte[] zip, string entryName, int declaredSize)
    {
        var name = Encoding.ASCII.GetBytes(entryName);
        for (var i = 0; i + 46 < zip.Length; i++)
        {
            var local = zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 3 && zip[i + 3] == 4;
            var central = zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 1 && zip[i + 3] == 2;
            var (nameOffset, sizeOffset) = local ? (30, 22) : central ? (46, 24) : (0, 0);
            if (nameOffset > 0 && zip.Skip(i + nameOffset).Take(name.Length).SequenceEqual(name))
            {
                BitConverter.GetBytes(declaredSize).CopyTo(zip, i + sizeOffset);
            }
        }

        return zip;
    }

    /// <summary>A source whose other files declare sizes near <see cref="long.MaxValue"/>.</summary>
    private sealed class LyingSource(byte[] taskData) : ITaskDataSource
    {
        public ValueTask<System.Collections.Generic.IReadOnlyList<TaskDataFile>> ListFilesAsync(System.Threading.CancellationToken cancellationToken = default) =>
            new([new TaskDataFile("TASKDATA.XML", taskData.Length), new TaskDataFile("A.BIN", long.MaxValue), new TaskDataFile("B.BIN", long.MaxValue)]);

        public ValueTask<Stream> OpenReadAsync(string path, System.Threading.CancellationToken cancellationToken = default) =>
            new(new MemoryStream(taskData));
    }

    /// <summary>The minimal set with another customer name, or none at all.</summary>
    private static string WithCustomerName(string? name) =>
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><CTR A="CTR1"""
        + "\""
        + (name is null ? string.Empty : " B=\"" + name + "\"")
        + " /></ISO11783_TaskData>";

    private static Task<LoadResult> LoadBytesAsync(byte[] bytes, LoadOptions? options = null)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", bytes);
        return TaskDataSet.LoadAsync(store, options, Ct);
    }

    /// <summary>The minimal set as UTF-8, with the given bytes as the customer name.</summary>
    private static byte[] WithCustomerNameBytes(string hex)
    {
        var parts = WithCustomerName("|").Split('|');
        var name = hex.Split(' ').Select(h => Convert.ToByte(h, 16));
        return [.. Encoding.UTF8.GetBytes(parts[0]), .. name, .. Encoding.UTF8.GetBytes(parts[1])];
    }

    /// <summary>Windows-1250 (Central European), which .NET 10 provides only after registering the code page provider.</summary>
    private static Encoding WindowsLatin2
    {
        get
        {
#if NET
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
            return Encoding.GetEncoding(1250);
        }
    }

    private static byte[] WindowsLatin2Bytes(string text) => WindowsLatin2.GetBytes(text);

    private static bool IsWindows => Path.DirectorySeparatorChar == '\\';

    private static int RunProcess(string fileName, string arguments)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit();
        return process.ExitCode;
    }

    private static void RunIcacls(string path, params string[] arguments)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "icacls", "\"" + path + "\" " + string.Join(" ", arguments))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private static byte[] Latin1(string text) => text.Select(c => c <= 0xFF ? (byte)c : (byte)'?').ToArray();

    private static void WriteFile(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static void AddEntry(ZipArchive archive, string name, string content, CompressionLevel level = CompressionLevel.NoCompression)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name, level).Open());
        writer.Write(content);
    }

    private static byte[] CreateZip(params (string Name, string Content)[] entries) =>
        CreateZip(CompressionLevel.NoCompression, entries);

    private static byte[] CreateZip(CompressionLevel level, params (string Name, string Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                AddEntry(archive, name, content, level);
            }
        }

        return buffer.ToArray();
    }

    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }

    // ---- Membership -------------------------------------------------------------------------

    [Fact]
    public async Task Contains_is_true_for_elements_under_the_task_data_or_the_link_list()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" };
        var station = new IsoBaseStation();
        var other = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var foreign = new IsoCustomer();
        other.TaskData.Customers.Add(foreign);
        var group = new IsoLinkGroup { Id = new IsoId("LGP", 1), Type = IsoLinkGroupType.Uuids };
        var list = new IsoLinkList
        {
            VersionMajor = IsoVersion.V4,
            VersionMinor = 3,
            ManagementSoftwareManufacturer = "FMIS",
            ManagementSoftwareVersion = "1.0",
            DataTransferOrigin = IsoDataTransferOrigin.Fmis,
        };
        list.Groups.Add(group);

        Assert.False(set.Contains(customer));
        set.TaskData.Customers.Add(customer);
        set.TaskData.BaseStations.Add(station);
        Assert.True(set.Contains(customer));
        Assert.True(set.Contains(set.TaskData));
        Assert.False(set.Contains(foreign));
        Assert.False(set.Contains(group));
        set.LinkList = list;
        Assert.True(set.Contains(group));
        Assert.True(set.Contains(list));
        var replacement = new IsoLinkList
        {
            VersionMajor = IsoVersion.V4,
            VersionMinor = 3,
            ManagementSoftwareManufacturer = "FMIS",
            ManagementSoftwareVersion = "1.0",
            DataTransferOrigin = IsoDataTransferOrigin.Fmis,
        };
        set.LinkList = replacement;
        Assert.False(set.Contains(group));
        Assert.True(set.Contains(replacement));
        set.LinkList = list;
        Assert.Throws<ArgumentNullException>(() => set.Contains(null!));

        set.TaskData.Customers.Remove(customer);
        set.LinkList = null;
        Assert.False(set.Contains(customer));
        Assert.False(set.Contains(group));

        set.TaskData.ManagementSoftwareManufacturer = "FMIS";
        set.TaskData.ManagementSoftwareVersion = "1.0";
        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);
        Assert.False(result.HasErrors);
        Assert.False(set.Contains(station));
    }
}
