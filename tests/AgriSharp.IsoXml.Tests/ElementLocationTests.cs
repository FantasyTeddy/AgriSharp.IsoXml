using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// Every operation locates an element the same way: by its path in the file it was read from, also in an external file;
/// and each element names its code.
/// </summary>
public sealed class ElementLocationTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reading_a_region_locates_a_ring_of_an_external_file_as_validation_does()
    {
        var set = await LoadAsync(
            """<CTR A="CTR1" B="Miller"/><XFR A="PFD00001" B="1"/>""",
            ("PFD00001.XML", """<XFC><PFD A="PFD1" C="F" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="47.1" D="8.1"/><PNT A="2" C="47.2" D="8.1"/></LSG></PLN></PFD></XFC>"""));

        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);
        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var read = Assert.Single(region.Diagnostics, d => d.Code == "ISOX3003").Location;
        Assert.Equal(new DiagnosticLocation("PFD00001.XML", ElementPath: "XFC/PFD[0]/PLN[0]/LSG[0]"), read);
        Assert.Equal(read, Assert.Single(validation.Diagnostics, d => d.Code == "ISOX3003").Location);
    }

    [Fact]
    public async Task Reading_points_locates_a_point_of_an_external_file()
    {
        // The partfield is the second in the model, but the first in its file.
        var set = await LoadAsync(
            """<PFD A="PFD1" C="F" D="1"/><XFR A="PFD00001" B="1"/>""",
            ("PFD00001.XML", """<XFC><PFD A="PFD2" C="G" D="1"><PNT A="2" C="47.1"/></PFD></XFC>"""));

        var points = await set.ReadPointsAsync(set.TaskData.Partfields[1].Points, Ct);

        var location = Assert.Single(points.Diagnostics, d => d.Code == "ISOX1007").Location;
        Assert.Equal(new DiagnosticLocation("PFD00001.XML", ElementPath: "XFC/PFD[0]/PNT[0]"), location);
    }

    [Fact]
    public async Task Grids_and_timelogs_of_a_task_in_an_external_file_are_located_there()
    {
        var set = await LoadAsync(
            """<XFR A="TSK00001" B="1"/>""",
            ("TSK00001.XML", """<XFC><TSK A="TSK1" G="1"><GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" H="6" I="1"/><TLG C="1"/></TSK></XFC>"""));
        var task = set.TaskData.Tasks[0];

        var grid = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(task.Grids[0], Ct));
        var timeLog = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(task.TimeLogs[0], Ct));

        Assert.Equal(new DiagnosticLocation("TSK00001.XML", ElementPath: "XFC/TSK[0]/GRD[0]"), grid.Location);
        Assert.Equal(new DiagnosticLocation("TSK00001.XML", ElementPath: "XFC/TSK[0]/TLG[0]"), timeLog.Location);
    }

    [Fact]
    public async Task An_element_in_the_main_file_is_located_from_the_root()
    {
        var set = await LoadAsync("""<TSK A="TSK1" G="1"><GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" H="6" I="1"/></TSK>""");

        var grid = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));

        Assert.Equal(new DiagnosticLocation("TASKDATA.XML", ElementPath: "ISO11783_TaskData/TSK[0]/GRD[0]"), grid.Location);
    }

    [Fact]
    public async Task Every_operation_names_the_files_of_a_set_in_a_folder_as_loading_does()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(Root + """<CTR A="CTR1"/><XFR A="PFD00001" B="1"/></ISO11783_TaskData>"""));
        store.SetFile(
            "TASKDATA/PFD00001.XML",
            Encoding.UTF8.GetBytes("""<XFC><PFD A="PFD1" C="F" D="1" Z="1"><PLN A="1"><LSG A="1"><PNT A="2" C="47.1" D="8.1"/><PNT A="2" C="47.2" D="8.1"/></LSG></PLN></PFD></XFC>"""));
        var load = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var set = load.TaskDataSet;

        var validation = await set.ValidateAsync(cancellationToken: Ct);
        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);

        var missing = new DiagnosticLocation("TASKDATA/TASKDATA.XML", ElementPath: "ISO11783_TaskData/CTR[0]", ElementId: IsoId.Parse("CTR1"));
        Assert.Equal(missing, Assert.Single(validation.Diagnostics, d => d.Code == "ISOX1005").Location);
        Assert.Equal("TASKDATA/PFD00001.XML", Assert.Single(load.Diagnostics, d => d.Code == "ISOX1003").Location.FilePath);
        var ring = new DiagnosticLocation("TASKDATA/PFD00001.XML", ElementPath: "XFC/PFD[0]/PLN[0]/LSG[0]");
        Assert.Equal(ring, Assert.Single(validation.Diagnostics, d => d.Code == "ISOX3003").Location);
        Assert.Equal(ring, Assert.Single(region.Diagnostics).Location);
    }

    [Fact]
    public async Task Every_operation_names_a_file_of_a_set_in_a_folder_as_loading_does()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(
            Root + """<XFR A="FRM00001" B="1"/><TSK A="TSK1" G="1"><GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" H="6" I="1"/><TLG A="TLG00001" C="1"/></TSK>"""
            + """<PFD A="PFD1" C="F" D="1"><PNT A="2" C="" D="" J="PNT00001"/></PFD></ISO11783_TaskData>"""));
        store.SetFile("TASKDATA/FRM00001.XML", Encoding.UTF8.GetBytes("""<XFC><FRM A="FRM1" B="Farm"></XFC>"""));
        store.SetFile("TASKDATA/PNT00001.BIN", new byte[24]);
        var load = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var set = load.TaskDataSet;
        var task = set.TaskData.Tasks[0];

        var validation = await set.ValidateAsync(cancellationToken: Ct);
        var points = await set.ReadPointsAsync(set.TaskData.Partfields[0].Points, Ct);
        var grid = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(task.Grids[0], Ct));
        var timeLog = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(task.TimeLogs[0], Ct));

        var unreadable = Assert.Single(load.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable);
        Assert.Equal("TASKDATA/FRM00001.XML", unreadable.Location.FilePath);
        var validated = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable);
        Assert.Equal(unreadable.Location, validated.Location);
        Assert.Equal("TASKDATA/PNT00001.BIN", Assert.Single(points.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PointFileTruncated).Location.FilePath);
        Assert.Equal("TASKDATA/GRD00001.BIN", grid.Location!.FilePath);
        Assert.Equal("TASKDATA/TLG00001.XML", timeLog.Location!.FilePath);
    }

    [Fact]
    public async Task A_timelog_header_and_a_grid_file_of_a_set_in_a_folder_are_named_with_the_folder()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(
            Root + """<TSK A="TSK1" G="1"><GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" H="6" I="1"/><TLG A="TLG00001" C="1"/></TSK></ISO11783_TaskData>"""));
        store.SetFile("TASKDATA/GRD00001.BIN", [0, 0]);
        store.SetFile("TASKDATA/TLG00001.XML", Encoding.UTF8.GetBytes("<TIM"));
        store.SetFile("TASKDATA/TLG00001.BIN", System.Array.Empty<byte>());
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        var task = set.TaskData.Tasks[0];

        var grid = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(task.Grids[0], Ct));
        var header = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(task.TimeLogs[0], Ct));

        Assert.Equal("TASKDATA/GRD00001.BIN", grid.Location!.FilePath);
        Assert.StartsWith("The grid file 'GRD00001.BIN' has 2 bytes", grid.Message, System.StringComparison.Ordinal);
        Assert.Equal("TASKDATA/TLG00001.XML", header.Location!.FilePath);
        Assert.Contains("'TASKDATA/TLG00001.XML'", header.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_single_xml_file_keeps_its_name_in_later_operations()
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "isoxml-location-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            var path = System.IO.Path.Combine(folder, "Field1.xml");
            System.IO.File.WriteAllText(path, Root + """<CTR A="CTR1"/></ISO11783_TaskData>""");
            var load = await TaskDataSet.LoadAsync(path, cancellationToken: Ct);

            var validation = await load.TaskDataSet.ValidateAsync(cancellationToken: Ct);

            Assert.Equal("Field1.xml", Assert.Single(load.Diagnostics, d => d.Code == "ISOX1005").Location.FilePath);
            Assert.Equal("Field1.xml", Assert.Single(validation.Diagnostics, d => d.Code == "ISOX1005").Location.FilePath);
        }
        finally
        {
            System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Each_element_names_its_code_as_its_paths_use_it()
    {
        var set = await LoadAsync(
            """<CTR A="CTR1" B="Miller"/><XFR A="PFD00001" B="1"/>""",
            ("PFD00001.XML", """<XFC><PFD A="PFD1" C="F" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="47.1" D="8.1"/><PNT A="2" C="47.2" D="8.1"/></LSG></PLN></PFD></XFC>"""));
        var lineString = set.TaskData.Partfields[0].Polygons[0].LineStrings[0];
        var ring = Assert.Single((await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct)).Diagnostics);

        Assert.Equal("ISO11783_TaskData", set.TaskData.ElementCode);
        Assert.Equal("CTR", set.TaskData.Customers[0].ElementCode);
        Assert.Equal(set.TaskData.Customers[0].Id!.Value.TypeCode, set.TaskData.Customers[0].ElementCode);
        Assert.Equal("TSK", new IsoTask().ElementCode);
        Assert.Same(lineString, ring.Element);
        Assert.EndsWith("/" + lineString.ElementCode + "[0]", ring.Location.ElementPath, System.StringComparison.Ordinal);
        Assert.Equal(
            ["XFC", "PFD", "PLN", "LSG"],
            ring.Location.ElementPath!.Split('/').Select(s => s.Split('[')[0]));
        Assert.Equal(
            ["PFD", "PLN", "LSG"],
            new IsoElement[] { set.TaskData.Partfields[0], set.TaskData.Partfields[0].Polygons[0], lineString }.Select(e => e.ElementCode));
    }

    private static async Task<TaskDataSet> LoadAsync(string children, params (string Name, string Content)[] files)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + children + "</ISO11783_TaskData>"));
        foreach (var (name, content) in files)
        {
            store.SetFile(name, Encoding.UTF8.GetBytes(content));
        }

        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }
}
