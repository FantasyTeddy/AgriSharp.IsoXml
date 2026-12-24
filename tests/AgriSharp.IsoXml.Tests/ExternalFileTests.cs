using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>External files (XFR): elements of the set kept in further XML files next to TASKDATA.XML.</summary>
public sealed class ExternalFileTests : IDisposable
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string TaskData = Root
        + """<CTR A="CTR1" B="Miller"/><TSK A="TSK1" G="1"/><XFR A="TSK00001" B="1"/><TSK A="TSK4" G="1"/>"""
        + "</ISO11783_TaskData>";

    private const string External =
        """<XFC><TSK A="TSK2" C="CTR1" G="1"/><P_Note X="1"/><TSK A="TSK3" G="2"/></XFC>""";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "isoxml-xfr-tests-" + Guid.NewGuid().ToString("N"));

    public ExternalFileTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Elements_of_external_files_are_part_of_the_model_where_they_are_referenced()
    {
        var result = await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct);

        var set = result.TaskDataSet;
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity >= Diagnostics.DiagnosticSeverity.Warning);
        Assert.Equal(["TSK1", "TSK2", "TSK3", "TSK4"], set.TaskData.Tasks.Select(t => t.Id!.Value.ToString()));
        Assert.Same(set.TaskData.Customers[0], set.TaskData.Tasks[1].Customer!.Target);
        Assert.Equal(["TSK00001"], set.ExternalFiles.Select(f => f.Name));
        Assert.Equal("TSK00001", set.GetExternalFile(set.TaskData.Tasks[2]));
        Assert.Null(set.GetExternalFile(set.TaskData.Tasks[0]));
        Assert.Equal(["TLG00001.BIN"], set.Files.Select(f => f.Name));
    }

    [Fact]
    public async Task Saving_writes_each_element_back_to_its_file()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        var target = new MemoryTaskDataStore();

        await set.SaveAsync(target, cancellationToken: Ct);

        var taskData = Text(target, "TASKDATA.XML");
        Assert.Contains("""<TSK A="TSK1" G="1" />""", taskData, StringComparison.Ordinal);
        Assert.Contains("""<XFR A="TSK00001" B="1" />""", taskData, StringComparison.Ordinal);
        Assert.DoesNotContain("TSK2", taskData, StringComparison.Ordinal);
        var external = Text(target, "TSK00001.XML");
        Assert.Contains("""<TSK A="TSK2" C="CTR1" G="1" />""", external, StringComparison.Ordinal);
        Assert.Contains("""<P_Note X="1" />""", external, StringComparison.Ordinal);
        Assert.True(external.IndexOf("TSK2", StringComparison.Ordinal) < external.IndexOf("P_Note", StringComparison.Ordinal));
        Assert.True(external.IndexOf("P_Note", StringComparison.Ordinal) < external.IndexOf("TSK3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Merging_writes_everything_to_taskdata()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        var target = new MemoryTaskDataStore();

        await set.SaveAsync(target, new SaveOptions { ExternalFiles = ExternalFilesMode.Merge }, Ct);

        var taskData = Text(target, "TASKDATA.XML");
        Assert.DoesNotContain("XFR", taskData, StringComparison.Ordinal);
        Assert.Contains("TSK3", taskData, StringComparison.Ordinal);
        Assert.DoesNotContain("TSK00001.XML", target.Paths);
        Assert.Equal(["TSK00001"], set.ExternalFiles.Select(f => f.Name));
    }

    [Fact]
    public async Task A_single_xml_save_merges_external_files()
    {
        var set = (await TaskDataSet.LoadAsync(Store(withTimeLog: false), cancellationToken: Ct)).TaskDataSet;
        var path = Path.Combine(_root, "out.xml");

        var result = await set.SaveAsync(path, cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        var xml = File.ReadAllText(path);
        Assert.Contains("TSK2", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("XFR", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Elements_can_be_moved_between_files()
    {
        var source = Store();
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes("""<XFC><TSK A="TSK2" C="CTR1" G="1"/><TSK A="TSK3" G="2"/></XFC>"""));
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;

        set.MoveToExternalFile(set.TaskData.Tasks[0], "TSK00002");
        set.MoveToTaskData(set.TaskData.Tasks[1]);
        set.MoveToTaskData(set.TaskData.Tasks[2]);
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal(["TSK00002"], set.ExternalFiles.Select(f => f.Name));
        Assert.DoesNotContain("TSK00001.XML", target.Paths);
        Assert.Contains("TSK1", Text(target, "TSK00002.XML"), StringComparison.Ordinal);
        var taskData = Text(target, "TASKDATA.XML");
        Assert.Contains("""<XFR A="TSK00002" B="1" />""", taskData, StringComparison.Ordinal);
        Assert.DoesNotContain("TSK00001", taskData, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_back_to_a_folder_keeps_a_file_that_holds_only_unknown_content()
    {
        var folder = Folder();
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        set.TaskData.Tasks[1].Designator = "changed";
        await set.SaveAsync(cancellationToken: Ct);
        Assert.Contains("changed", File.ReadAllText(Path.Combine(folder, "TSK00001.XML")), StringComparison.Ordinal);

        set.MoveToTaskData(set.TaskData.Tasks[1]);
        set.MoveToTaskData(set.TaskData.Tasks[2]);
        await set.SaveAsync(cancellationToken: Ct);

        var external = File.ReadAllText(Path.Combine(folder, "TSK00001.XML"));
        Assert.Contains("P_Note", external, StringComparison.Ordinal);
        Assert.DoesNotContain("TSK2", external, StringComparison.Ordinal);
        var reloaded = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;
        Assert.Equal(4, reloaded.TaskData.Tasks.Count);
        Assert.Equal(["TSK00001"], reloaded.ExternalFiles.Select(f => f.Name));
    }

    [Fact]
    public async Task A_single_xml_load_brings_its_external_files()
    {
        var folder = Folder();
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "x");

        var result = await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct);

        Assert.Equal(4, result.TaskDataSet.TaskData.Tasks.Count);
        Assert.StartsWith("2 file(s)", Assert.Single(result.Diagnostics, d => d.Code == "ISOX5008").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_external_file_is_an_error_and_its_reference_is_kept()
    {
        var source = new MemoryTaskDataStore();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var target = new MemoryTaskDataStore();
        var saved = await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("ISOX5015", Assert.Single(result.Diagnostics).Code);
        Assert.Equal("ISOX5015", Assert.Single(saved.Diagnostics).Code);
        Assert.Equal(["TSK00001"], result.TaskDataSet.ExternalFiles.Select(f => f.Name));
        Assert.Contains("""<XFR A="TSK00001" B="1" />""", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_damaged_external_file_is_an_error_and_kept_unchanged()
    {
        var source = Store();
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes("<XFC><TSK"));

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var target = new MemoryTaskDataStore();
        var saved = await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);
        var merged = await result.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { ExternalFiles = ExternalFilesMode.Merge }, Ct);

        Assert.Equal("ISOX5016", Assert.Single(result.Diagnostics).Code);
        Assert.Equal(2, result.TaskDataSet.TaskData.Tasks.Count);
        Assert.Contains("saved unchanged", Assert.Single(saved.Diagnostics).Message, StringComparison.Ordinal);
        Assert.Equal("<XFC><TSK", Text(target, "TSK00001.XML"));
        Assert.Contains("left out", Assert.Single(merged.Diagnostics).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Diagnostics_about_elements_of_external_files_name_that_file()
    {
        var source = Store();
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes("""<XFC><TSK A="TSK2" G="1"/><TSK A="TSK3" C="CTR9" G="1"/></XFC>"""));

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);

        var unresolved = Assert.Single(result.Diagnostics);
        Assert.Equal("TSK00001.XML", unresolved.Location.FilePath);
        Assert.Equal("XFC/TSK[1]", unresolved.Location.ElementPath);
    }

    [Fact]
    public async Task A_file_referenced_twice_is_read_once()
    {
        var source = Store();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(new StringBuilder(TaskData).Replace("</ISO11783_TaskData>", """<XFR A="TSK00001" B="1"/></ISO11783_TaskData>""").ToString()));

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);

        _ = Assert.Single(result.Diagnostics, d => d.Code == "ISOX5017");
        Assert.Equal(4, result.TaskDataSet.TaskData.Tasks.Count);
    }

    [Fact]
    public async Task Invalid_placements_are_rejected()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        var task = set.TaskData.Tasks[0];
        task.TimeLogs.Add(new IsoTimeLog { FileName = "TLG00001", Type = IsoTimeLogType.Binary });

        _ = Assert.Throws<ArgumentException>(() => set.Files.Set("tsk00001.xml", [1]));
        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(task, "TSK1"));
        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(task, "tsk00002"));
        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(task.TimeLogs[0], "TSK00002"));
        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(task, "TLG00001"));
        Assert.Equal("TSK00001", set.GetExternalFile(set.TaskData.Tasks[1]));
    }

    [Fact]
    public async Task Placement_belongs_to_the_element_object()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        var task = set.TaskData.Tasks[1];

        Assert.True(set.TaskData.Tasks.Remove(task));
        set.TaskData.Tasks.Add(task);
        var copy = (IsoTask)task.DeepClone();

        Assert.Equal("TSK00001", set.GetExternalFile(task));
        Assert.Null(set.GetExternalFile(copy));
    }

    [Fact]
    public async Task A_file_with_only_unknown_content_is_kept()
    {
        var folder = Folder();
        File.WriteAllText(Path.Combine(folder, "PDT00001.XML"), """<XFC><PDT A="PDT1" B="Wheat"/></XFC>""");
        File.WriteAllText(
            Path.Combine(folder, "TASKDATA.XML"),
            new StringBuilder(TaskData).Replace("""<TSK A="TSK1" G="1"/>""", """<XFR A="PDT00001" B="1"/><TSK A="TSK1" G="1"/>""").ToString());
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        await set.SaveAsync(cancellationToken: Ct);
        var merged = new MemoryTaskDataStore();
        await set.SaveAsync(merged, new SaveOptions { ExternalFiles = ExternalFilesMode.Merge }, Ct);

        Assert.Equal(["PDT00001", "TSK00001"], set.ExternalFiles.Select(f => f.Name));
        Assert.Contains("Wheat", File.ReadAllText(Path.Combine(folder, "PDT00001.XML")), StringComparison.Ordinal);
        Assert.Contains("""<XFR A="PDT00001" B="1" />""", File.ReadAllText(Path.Combine(folder, "TASKDATA.XML")), StringComparison.Ordinal);
        var xml = Text(merged, "TASKDATA.XML");
        Assert.True(xml.IndexOf("Miller", StringComparison.Ordinal) < xml.IndexOf("Wheat", StringComparison.Ordinal));
        Assert.True(xml.IndexOf("Wheat", StringComparison.Ordinal) < xml.IndexOf("TSK1", StringComparison.Ordinal));
        Assert.Contains("P_Note", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_order_survives_inserts_and_moves()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        set.TaskData.Tasks.Insert(0, new IsoTask { Id = IsoId.Parse("TSK0"), Status = IsoTaskStatus.Planned });
        set.MoveToTaskData(set.TaskData.Tasks[2]);

        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);
        var reloaded = (await TaskDataSet.LoadAsync(target, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal(["TSK0", "TSK1", "TSK2", "TSK3", "TSK4"], reloaded.TaskData.Tasks.Select(t => t.Id!.Value.ToString()));
        Assert.Equal("TSK00001", reloaded.GetExternalFile(reloaded.TaskData.Tasks[3]));
        Assert.Null(reloaded.GetExternalFile(reloaded.TaskData.Tasks[2]));
    }

    [Fact]
    public async Task Diagnostics_about_elements_of_taskdata_count_only_its_own_elements()
    {
        var source = Store();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(new StringBuilder(TaskData).Replace("""<TSK A="TSK4" G="1"/>""", """<TSK A="TSK4" C="CTR9" G="1"/>""").ToString()));

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);

        var unresolved = Assert.Single(result.Diagnostics, d => d.Code == "ISOX2001");
        Assert.Equal("TASKDATA.XML", unresolved.Location.FilePath);
        Assert.Equal("ISO11783_TaskData/TSK[1]", unresolved.Location.ElementPath);
    }

    [Fact]
    public async Task Removing_an_external_file_resolves_a_missing_one()
    {
        var source = new MemoryTaskDataStore();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;
        var external = Assert.Single(set.ExternalFiles);
        Assert.False(external.IsAvailable);

        Assert.True(set.RemoveExternalFile("tsk00001"));
        var saved = await set.SaveAsync(source, cancellationToken: Ct);

        Assert.Empty(saved.Diagnostics);
        Assert.Empty(set.ExternalFiles);
        Assert.DoesNotContain("XFR", Text(source, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removing_an_external_file_moves_its_elements_and_deletes_it()
    {
        var folder = Folder();
        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        Assert.True(set.RemoveExternalFile("TSK00001"));
        Assert.False(set.RemoveExternalFile("TSK00001"));
        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(set.TaskData.Tasks[0], "TSK00001"));
        await set.SaveAsync(cancellationToken: Ct);

        Assert.False(File.Exists(Path.Combine(folder, "TSK00001.XML")));
        var reloaded = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;
        Assert.Equal(["TSK1", "TSK2", "TSK3", "TSK4"], reloaded.TaskData.Tasks.Select(t => t.Id!.Value.ToString()));
        Assert.Contains("P_Note", File.ReadAllText(Path.Combine(folder, "TASKDATA.XML")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Files_next_to_a_single_xml_that_are_not_in_the_set_are_not_overwritten()
    {
        var folder = Folder();
        File.WriteAllText(Path.Combine(folder, "TSK00009.XML"), "keep");
        var set = (await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct)).TaskDataSet;

        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(set.TaskData.Tasks[0], "TSK00009"));
        _ = Assert.Throws<ArgumentException>(() => set.Files.Set("tsk00009.xml", [1]));
    }

    [Fact]
    public async Task An_invalid_external_file_name_is_reported_and_no_file_is_read()
    {
        var source = Store();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(new StringBuilder(TaskData).Replace("""<XFR A="TSK00001" B="1"/>""", """<XFR A="TLG00001" B="1"/>""").ToString()));
        source.SetFile("TLG00001.XML", Encoding.UTF8.GetBytes("<TIM/>"));

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var target = new MemoryTaskDataStore();
        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        _ = Assert.Single(result.Diagnostics, d => d.Code == "ISOX5018");
        Assert.Contains(result.TaskDataSet.Files, f => f.Name == "TLG00001.XML");
        Assert.Contains("""<XFR A="TLG00001" B="1" />""", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_file_is_left_out_with_its_reference_when_merging()
    {
        var source = new MemoryTaskDataStore();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;
        var target = new MemoryTaskDataStore();

        var saved = await set.SaveAsync(target, new SaveOptions { ExternalFiles = ExternalFilesMode.Merge }, Ct);

        Assert.Contains("left out", Assert.Single(saved.Diagnostics).Message, StringComparison.Ordinal);
        Assert.DoesNotContain("XFR", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_external_file_too_large_to_read_is_copied_from_the_source()
    {
        var source = Store();
        var large = External + new string(' ', 2000);
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes(large));
        var result = await TaskDataSet.LoadAsync(source, new LoadOptions { MaxXmlFileSize = 1000 }, Ct);
        var target = new MemoryTaskDataStore();

        var saved = await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("ISOX5016", Assert.Single(result.Diagnostics).Code);
        Assert.Contains("saved unchanged", Assert.Single(saved.Diagnostics).Message, StringComparison.Ordinal);
        Assert.Equal(large, Text(target, "TSK00001.XML"));
    }

    [Fact]
    public async Task An_external_file_nested_too_deep_is_reported_and_kept()
    {
        var source = Store();
        var nested = "<XFC>" + TestText.Nested(256) + "</XFC>";
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes(nested));
        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var target = new MemoryTaskDataStore();

        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        var unreadable = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX5016", unreadable.Code);
        Assert.Contains("256 levels deep", unreadable.Message, StringComparison.Ordinal);
        Assert.Equal(nested, Text(target, "TSK00001.XML"));
    }

    [Fact]
    public async Task Saving_back_to_a_zip_rewrites_external_files()
    {
        var zip = Path.Combine(_root, "set.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(Folder(), zip);
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        set.TaskData.Tasks[2].Designator = "zipped";
        set.MoveToExternalFile(set.TaskData.Tasks[3], "TSK00002");
        await set.SaveAsync(cancellationToken: Ct);
        var reloaded = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal("zipped", reloaded.TaskData.Tasks[2].Designator);
        Assert.Equal("TSK00002", reloaded.GetExternalFile(reloaded.TaskData.Tasks[3]));
        Assert.Equal(["TSK1", "TSK2", "TSK3", "TSK4"], reloaded.TaskData.Tasks.Select(t => t.Id!.Value.ToString()));
    }

    [Fact]
    public async Task Normalizing_keeps_the_files_and_their_unknown_content()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        var target = new MemoryTaskDataStore();

        await set.SaveAsync(target, new SaveOptions { Normalize = true }, Ct);
        var reloaded = (await TaskDataSet.LoadAsync(target, cancellationToken: Ct)).TaskDataSet;

        Assert.Contains("P_Note", Text(target, "TSK00001.XML"), StringComparison.Ordinal);
        Assert.Equal(4, reloaded.TaskData.Tasks.Count);
        Assert.Equal("TSK00001", reloaded.GetExternalFile(reloaded.TaskData.Tasks.Single(t => t.Id!.Value.ToString() == "TSK3")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task List_order_survives_a_file_that_holds_elements_of_several_types(bool normalize)
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        var customer = new IsoCustomer { Id = IsoId.Parse("CTR0"), LastName = "Baker" };
        set.TaskData.Customers.Insert(0, customer);
        set.MoveToExternalFile(customer, "TSK00001");

        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, new SaveOptions { Normalize = normalize }, Ct);
        var reloaded = (await TaskDataSet.LoadAsync(target, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal(["CTR0", "CTR1"], reloaded.TaskData.Customers.Select(c => c.Id!.Value.ToString()));
        Assert.Equal(["TSK1", "TSK2", "TSK3", "TSK4"], reloaded.TaskData.Tasks.Select(t => t.Id!.Value.ToString()));
        Assert.Equal("TSK00001", reloaded.GetExternalFile(reloaded.TaskData.Customers[0]));
    }

    [Fact]
    public async Task List_order_survives_a_file_that_is_referenced_twice()
    {
        var source = new MemoryTaskDataStore();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            Root + """<XFR A="TSK00001" B="1"/><XFR A="TSK00001" B="1"/><TSK A="TSK1" G="1"/><TSK A="TSK2" G="1"/></ISO11783_TaskData>"""));
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes("""<XFC><TSK A="TSK9" G="1"/></XFC>"""));
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;
        var task = set.TaskData.Tasks[0];
        Assert.True(set.TaskData.Tasks.Remove(task));
        set.TaskData.Tasks.Add(task);

        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);
        var reloaded = (await TaskDataSet.LoadAsync(target, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal(["TSK1", "TSK2", "TSK9"], reloaded.TaskData.Tasks.Select(t => t.Id!.Value.ToString()));
    }

    [Fact]
    public async Task An_emptied_new_file_does_not_overwrite_a_file_that_took_its_name()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        var task = set.TaskData.Tasks[0];
        set.MoveToExternalFile(task, "TSK00002");
        set.MoveToTaskData(task);
        set.Files.Set("TSK00002.XML", [1]);

        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(task, "TSK00002"));
        Assert.Null(set.GetExternalFile(task));
    }

    [Fact]
    public async Task Attached_files_are_not_external_file_content()
    {
        var source = new MemoryTaskDataStore();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + """<XFR A="AFE00001" B="1"/><XFR A="CTR00001" B="1"/></ISO11783_TaskData>"""));
        source.SetFile("AFE00001.XML", Encoding.UTF8.GetBytes("""<XFC/>"""));
        source.SetFile("CTR00001.XML", Encoding.UTF8.GetBytes("""<XFC><CTR A="CTR1" B="Miller"/><AFE A="LINKLIST.XML" B="2" C="1" D="1"/></XFC>"""));
        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var set = result.TaskDataSet;
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        _ = Assert.Single(result.Diagnostics, d => d.Code == "ISOX5018");
        Assert.Empty(set.TaskData.AttachedFiles);
        Assert.Contains("""<AFE A="LINKLIST.XML" """, Text(target, "CTR00001.XML"), StringComparison.Ordinal);
        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(new IsoAttachedFile(), "CTR00001"));
        _ = Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(set.TaskData.Customers[0], "AFE00002"));
        _ = Assert.Throws<InvalidOperationException>(() => set.RemoveExternalFile("CTR00001"));
        Assert.Equal("CTR00001", set.GetExternalFile(set.TaskData.Customers[0]));
    }

    [Fact]
    public async Task Removing_a_file_that_holds_an_element_taskdata_cannot_hold_as_unknown_fails_without_changes()
    {
        var source = Store();
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes("""<XFC><TSK A="TSK2" G="1"/><XFR A="TSK00009" B="1"/></XFC>"""));
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;

        _ = Assert.Throws<InvalidOperationException>(() => set.RemoveExternalFile("TSK00001"));
        Assert.Equal(["TSK00001"], set.ExternalFiles.Select(f => f.Name));
        Assert.Equal("TSK00001", set.GetExternalFile(set.TaskData.Tasks[1]));
    }

    [Fact]
    public async Task An_external_file_that_is_left_out_leaves_no_reference()
    {
        var source = Store();
        source.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes(External + new string(' ', 2000)));
        var result = await TaskDataSet.LoadAsync(source, new LoadOptions { MaxXmlFileSize = 1000, Detach = true }, Ct);
        var target = new MemoryTaskDataStore();

        var saved = await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Contains("could not be read at all", Assert.Single(saved.Diagnostics, d => d.Code == "ISOX5016").Message, StringComparison.Ordinal);
        Assert.DoesNotContain("TSK00001.XML", target.Paths);
        Assert.DoesNotContain("XFR", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Find_reaches_elements_read_from_an_external_file()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;

        var task = set.TaskData.Find<IsoTask>(IsoId.Parse("TSK2"));

        Assert.NotNull(task);
        Assert.Equal("TSK00001", set.GetExternalFile(task));
    }

    [Fact]
    public async Task An_empty_external_file_is_reported_and_saved_unchanged()
    {
        var source = Store();
        source.SetFile("TSK00001.XML", Array.Empty<byte>());
        var result = await TaskDataSet.LoadAsync(source, new LoadOptions { Detach = true }, Ct);
        var target = new MemoryTaskDataStore();

        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Contains("(The file is empty)", Assert.Single(result.Diagnostics, d => d.Code == "ISOX5016").Message, StringComparison.Ordinal);
        Assert.Empty(target.GetFile("TSK00001.XML"));
        Assert.Contains("XFR", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Merging_writes_no_reference_that_names_no_file()
    {
        var source = Store();
        source.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(new StringBuilder(TaskData).Replace("""<XFR A="TSK00001" B="1"/>""", """<XFR A="TLG00001" B="1"/>""").ToString()));
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;
        var target = new MemoryTaskDataStore();

        await set.SaveAsync(target, new SaveOptions { ExternalFiles = ExternalFilesMode.Merge }, Ct);

        Assert.DoesNotContain("XFR", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    private const string Capabilities =
        """<TCC A="A00082001CE00014" B="X25*Topcon Precision Agriculture*X25" C="3" D="55" E="6" F="254" G="2"/>""";

    [Fact]
    public async Task A_file_named_for_task_controller_capabilities_is_read_and_can_be_removed()
    {
        // As a real export has it: the schema's names for external files have no TCC.
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + """<XFR A="TCC00000" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("TCC00000.XML", Encoding.UTF8.GetBytes("<XFC>" + Capabilities + "</XFC>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var set = loaded.TaskDataSet;

        Assert.Equal(["ISOX5018"], loaded.Diagnostics.Select(d => d.Code));
        Assert.Equal("X25*Topcon Precision Agriculture*X25", Assert.Single(set.TaskData.TaskControllerCapabilities).Designator);
        Assert.Equal("TCC00000", set.GetExternalFile(set.TaskData.TaskControllerCapabilities[0]));
        await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct));

        var merged = new MemoryTaskDataStore();
        await set.SaveAsync(merged, new SaveOptions { ExternalFiles = ExternalFilesMode.Merge, Strict = true }, Ct);
        Assert.Contains("<TCC ", Text(merged, "TASKDATA.XML"), StringComparison.Ordinal);

        Assert.True(set.RemoveExternalFile("TCC00000"));
        var target = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(target, new SaveOptions { Strict = true }, Ct);
        Assert.Empty(saved.Diagnostics);
        Assert.Contains("<TCC ", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
        Assert.DoesNotContain("XFR", Text(target, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_named_for_task_controller_capabilities_referenced_twice_is_reported_as_loading_does()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            Root + """<XFR A="TCC00000" B="1"/><XFR A="TCC00000" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("TCC00000.XML", Encoding.UTF8.GetBytes("<XFC>" + Capabilities + "</XFC>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        static string[] Codes(IsoXmlResult result) => result.Diagnostics.Select(d => d.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray();

        Assert.Equal(["ISOX5017", "ISOX5018", "ISOX5018"], Codes(loaded));
        Assert.Equal(Codes(loaded), Codes(await loaded.TaskDataSet.ValidateAsync(cancellationToken: Ct)));
        Assert.Equal(Codes(loaded), Codes(await loaded.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct)));
    }

    [Fact]
    public async Task A_file_named_for_attached_files_is_read()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + """<XFR A="AFE00000" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("AFE00000.XML", Encoding.UTF8.GetBytes("""<XFC><AFE A="ABC00001.BIN" B="2" C="" D="1"/></XFC>"""));
        store.SetFile("ABC00001.BIN", [1]);
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);

        Assert.Contains(loaded.Diagnostics, d => d.Code == "ISOX5018");
        Assert.Equal("ABC00001.BIN", Assert.Single(loaded.TaskDataSet.TaskData.AttachedFiles).FileNameWithExtension);
    }

    [Fact]
    public async Task Task_controller_capabilities_in_a_file_of_another_name_stay_unknown_and_cannot_be_moved_there()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + Capabilities + """<XFR A="TSK00001" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes("""<XFC><TSK A="TSK1" G="1"/>""" + Capabilities + "</XFC>"));
        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var set = loaded.TaskDataSet;

        Assert.Equal(["ISOX1004"], loaded.Diagnostics.Select(d => d.Code));
        Assert.Single(set.TaskData.TaskControllerCapabilities);
        Assert.Throws<ArgumentException>(() => set.MoveToExternalFile(set.TaskData.TaskControllerCapabilities[0], "TSK00001"));
    }

    [Fact]
    public void An_external_file_can_hold_every_kind_of_the_root_its_schema_allows()
    {
        // The root, the external file root (XFC) and the file names an external file may have must list the same kinds;
        // a kind missing in XFC would stay unknown content when it is in an external file. The external file schemas
        // allow every kind of the root except attached files and task controller capabilities, which XFC also holds
        // for the files real sets name for them.
        var root = ChildCodes(typeof(IsoTaskData)).Except(["AFE", "TCC", "XFR"]).OrderBy(c => c, StringComparer.Ordinal);
        var external = ChildCodes(typeof(IsoExternalFileContents)).Except(["AFE", "TCC"]).OrderBy(c => c, StringComparer.Ordinal);
        Assert.Equal(ChildCodes(typeof(IsoTaskData)).Except(["XFR"]).OrderBy(c => c, StringComparer.Ordinal),
            ChildCodes(typeof(IsoExternalFileContents)).OrderBy(c => c, StringComparer.Ordinal));
        var names = ((string)typeof(TaskDataSet).GetField("Codes", BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!)
            .Split('|').OrderBy(c => c, StringComparer.Ordinal);

        Assert.Equal(root, external);
        Assert.Equal(root, names);

        static string[] ChildCodes(Type type) => type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<IsoChildAttribute>() is not null)
            .Select(p => p.PropertyType.GetGenericArguments()[0].GetCustomAttribute<IsoElementAttribute>()!.Code)
            .ToArray();
    }

    private static MemoryTaskDataStore Store(bool withTimeLog = true)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        store.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes(External));
        if (withTimeLog)
        {
            store.SetFile("TLG00001.BIN", [1, 2, 3]);
        }

        return store;
    }

    private string Folder()
    {
        var folder = Path.Combine(_root, "set-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "TASKDATA.XML"), TaskData);
        File.WriteAllText(Path.Combine(folder, "TSK00001.XML"), External);
        File.WriteAllText(Path.Combine(folder, "TLG00001.BIN"), "abc");
        return folder;
    }

    private static string Text(MemoryTaskDataStore store, string path) => Encoding.UTF8.GetString(store.GetFile(path));
}
