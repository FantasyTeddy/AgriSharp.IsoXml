using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// <see cref="TaskDataSet.ValidateAsync"/> checks each grid against its layout without reading its cells: the size of its
/// file, and for grid type 2 the treatment zone that says what a cell holds.
/// </summary>
public sealed class GridValidationTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Zones =
        """<TZN A="1" B="Low"><PDV A="0001" B="100"/></TZN><TZN A="3" B="Template"><PDV A="0001" B="0"/><PDV A="0006" B="0"/></TZN>""";

    /// <summary>3 columns, 2 rows.</summary>
    private const string Grid = """<GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<TaskDataSet> Load(string task, int? fileLength, string? externalTask = null, string fileName = "GRD00001.BIN")
    {
        var store = new MemoryTaskDataStore();
        var body = externalTask is null ? task : """<XFR A="TSK00001" B="1"/>""";
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + body + "</ISO11783_TaskData>"));
        if (externalTask is not null)
        {
            store.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes("<XFC>" + externalTask + "</XFC>"));
        }

        if (fileLength is { } length)
        {
            store.SetFile(fileName, new byte[length]);
        }

        var result = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        Assert.Empty(result.Diagnostics);
        return result.TaskDataSet;
    }

    private static string Task(string grid, string zones = Zones) => """<TSK A="TSK1" G="1">""" + zones + grid + "</TSK>";

    [Theory]
    [InlineData("""I="1"/>""", 6)]
    [InlineData("""I="2" J="3"/>""", 48)]
    public async Task A_grid_whose_file_matches_its_layout_gives_nothing(string typeAttributes, int length)
    {
        var set = await Load(Task(Grid + typeAttributes), length);

        Assert.Empty((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);
    }

    [Theory]
    [InlineData("""I="1"/>""", 5, 1, 6)]
    [InlineData("""I="1"/>""", 7, 1, 6)]
    [InlineData("""I="2" J="3"/>""", 47, 8, 48)]
    [InlineData("""I="2" J="1"/>""", 48, 4, 24)]
    public async Task A_grid_file_of_another_size_is_reported(string typeAttributes, int length, int cellSize, int expected)
    {
        var set = await Load(Task(Grid + typeAttributes), length);

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.GridFileSizeMismatch, diagnostic.Descriptor);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            $"The grid file 'GRD00001.BIN' has {length} bytes; 2 rows × 3 columns of {cellSize} bytes need {expected}", diagnostic.Message);
        Assert.Equal("TASKDATA.XML", diagnostic.Location.FilePath);
        Assert.Equal("ISO11783_TaskData/TSK[0]/GRD[0]", diagnostic.Location.ElementPath);
    }

    [Fact]
    public async Task A_task_with_two_grids_is_reported_at_the_second()
    {
        var second = """<GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" G="GRD00002" I="1"/>""";
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + Task(Grid + """I="1"/>""" + second) + "</ISO11783_TaskData>"));
        store.SetFile("GRD00001.BIN", new byte[6]);
        store.SetFile("GRD00002.BIN", new byte[6]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.TaskHasSeveralGrids, diagnostic.Descriptor);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("GRD is one of 2 grids of TSK TSK1; a task has at most one", diagnostic.Message);
        Assert.Equal("ISO11783_TaskData/TSK[0]/GRD[1]", diagnostic.Location.ElementPath);
    }

    [Fact]
    public async Task A_grid_file_another_element_names_too_is_reported_at_each_grid()
    {
        var other = """<TSK A="TSK2" G="1"><TZN A="1"><PDV A="0001" B="1"/></TZN>""" + Grid + """I="1"/></TSK>""";
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + Task(Grid + """I="1"/>""") + other + "</ISO11783_TaskData>"));
        store.SetFile("GRD00001.BIN", new byte[6]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var diagnostics = (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics;

        Assert.All(diagnostics, d => Assert.Equal(IsoXmlDiagnostics.GridFileShared, d.Descriptor));
        Assert.Equal(
            ["ISO11783_TaskData/TSK[0]/GRD[0]", "ISO11783_TaskData/TSK[1]/GRD[0]"],
            diagnostics.Select(d => d.Location.ElementPath));
        Assert.Equal(
            "The grid file 'GRD00001.BIN' of GRD of TSK TSK1 is also named by GRD of TSK TSK2; each grid has a file of its own",
            diagnostics[0].Message);
    }

    [Fact]
    public async Task A_grid_file_a_TimeLog_names_too_is_reported_with_the_TimeLog()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            Root + """<TSK A="TSK1" G="1">""" + Zones + Grid + """I="1"/><TLG A="GRD00001" C="1"/></TSK></ISO11783_TaskData>"""));
        store.SetFile("GRD00001.BIN", new byte[6]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var diagnostic = Assert.Single(
            (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.GridFileShared);

        Assert.Equal(
            "The grid file 'GRD00001.BIN' of GRD of TSK TSK1 is also named by TLG of TSK TSK1; each grid has a file of its own",
            diagnostic.Message);
    }

    [Fact]
    public async Task The_file_is_found_ignoring_case_and_named_as_the_set_has_it()
    {
        var set = await Load(Task(Grid + """I="1"/>"""), 5, fileName: "grd00001.bin");

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.StartsWith("The grid file 'grd00001.bin' has 5 bytes;", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_size_a_large_layout_needs_is_stated_exactly()
    {
        var set = await Load(Task("""<GRD A="47" B="8" C="0.0001" D="0.0002" E="4294967295" F="4294967295" G="GRD00001" I="2" J="3"/>"""), 1);

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(
            "The grid file 'GRD00001.BIN' has 1 bytes; 4294967295 rows × 4294967295 columns of 8 bytes need 147573952520956936200",
            diagnostic.Message);
    }

    [Theory]
    [InlineData("""I="2"/>""", "GRD of TSK TSK1 is of type 2, but it names no treatment zone, so its cells hold no values")]
    [InlineData("""I="2" J="9"/>""", "GRD of TSK TSK1 is of type 2, but its task has no treatment zone 9, so its cells hold no values")]
    public async Task A_type_2_grid_without_a_usable_zone_is_reported_and_its_size_is_not_checked(string typeAttributes, string message)
    {
        var set = await Load(Task(Grid + typeAttributes), 1);

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.GridZoneUnusable, diagnostic.Descriptor);
        Assert.Equal(message, diagnostic.Message);
    }

    [Fact]
    public async Task A_type_1_grid_in_a_task_without_treatment_zones_is_reported_and_its_size_still_checked()
    {
        var set = await Load(Task(Grid + """I="1"/>""", zones: string.Empty), 5);

        var diagnostics = (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics;

        Assert.Equal([IsoXmlDiagnostics.GridZoneUnusable, IsoXmlDiagnostics.GridFileSizeMismatch], diagnostics.Select(d => d.Descriptor));
        Assert.Equal("GRD of TSK TSK1 is of type 1, but its task has no treatment zones, so its cells hold no values", diagnostics[0].Message);
        Assert.Equal(DiagnosticSeverity.Error, diagnostics[0].Severity);
    }

    [Fact]
    public async Task A_type_2_grid_whose_zone_has_no_process_data_variables_is_reported()
    {
        var set = await Load(Task(Grid + """I="2" J="2"/>""", Zones + """<TZN A="2" B="Empty"/>"""), 0);

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.GridZoneUnusable, diagnostic.Descriptor);
        Assert.Equal(
            "GRD of TSK TSK1 is of type 2, but its treatment zone 2 has no process data variables, so its cells hold no values", diagnostic.Message);
    }

    [Fact]
    public async Task The_zone_of_a_type_2_grid_is_checked_even_without_rows_and_columns()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile(
            "TASKDATA.XML",
            Encoding.UTF8.GetBytes(Root + Task("""<GRD A="47" B="8" C="0.0001" D="0.0002" G="GRD00001" I="2" J="9"/>""") + "</ISO11783_TaskData>"));
        store.SetFile("GRD00001.BIN", new byte[1]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal(
            [IsoXmlDiagnostics.MissingRequiredAttribute, IsoXmlDiagnostics.MissingRequiredAttribute, IsoXmlDiagnostics.GridZoneUnusable],
            (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public async Task A_duplicated_zone_code_is_reported_once_and_the_grid_that_names_it_is_not_checked_further()
    {
        var set = await Load(Task(Grid + """I="2" J="3"/>""", Zones + """<TZN A="3" B="Again"><PDV A="0001" B="0"/></TZN>"""), 1);

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.DuplicateTreatmentZoneCode, diagnostic.Descriptor);
        Assert.Equal("ISO11783_TaskData/TSK[0]/TZN[2]", diagnostic.Location.ElementPath);
    }

    [Fact]
    public async Task A_type_1_grid_is_still_checked_when_a_zone_code_is_duplicated()
    {
        var set = await Load(Task(Grid + """I="1"/>""", Zones + """<TZN A="3" B="Again"><PDV A="0001" B="0"/></TZN>"""), 5);

        Assert.Equal(
            [IsoXmlDiagnostics.DuplicateTreatmentZoneCode, IsoXmlDiagnostics.GridFileSizeMismatch], (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public async Task Duplicated_zone_codes_are_reported_only_for_tasks_with_grids()
    {
        var set = await Load(Task("", Zones + """<TZN A="3" B="Again"><PDV A="0001" B="0"/></TZN>"""), null);

        Assert.Empty((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);
    }

    [Fact]
    public async Task A_duplicated_zone_code_in_an_external_file_is_located_there()
    {
        var set = await Load(
            task: "", fileLength: 6, externalTask: Task(Grid + """I="1"/>""", Zones + """<TZN A="3" B="Again"><PDV A="0001" B="0"/></TZN>"""));

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.DuplicateTreatmentZoneCode, diagnostic.Descriptor);
        Assert.Equal(("TSK00001.XML", "XFC/TSK[0]/TZN[2]"), (diagnostic.Location.FilePath, diagnostic.Location.ElementPath));
    }

    [Fact]
    public async Task A_missing_grid_file_is_reported_only_as_missing()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + Task(Grid + """I="1"/>""") + "</ISO11783_TaskData>"));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal([IsoXmlDiagnostics.ReferencedFileMissing], (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public async Task A_grid_in_an_external_file_is_located_there()
    {
        var set = await Load(task: "", fileLength: 5, externalTask: Task(Grid + """I="1"/>"""));

        var diagnostic = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.GridFileSizeMismatch, diagnostic.Descriptor);
        Assert.Equal("TSK00001.XML", diagnostic.Location.FilePath);
        Assert.Equal("XFC/TSK[0]/GRD[0]", diagnostic.Location.ElementPath);
    }

    [Fact]
    public async Task Loading_and_saving_do_not_check_grids_against_their_layout()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + Task(Grid + """I="1"/>""") + "</ISO11783_TaskData>"));
        store.SetFile("GRD00001.BIN", new byte[5]);

        var loaded = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var saved = await loaded.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Empty(loaded.Diagnostics);
        Assert.Empty(saved.Diagnostics);
    }
}
