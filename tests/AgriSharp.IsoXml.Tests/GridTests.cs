using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Grids;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Reading, changing and writing the cells of grids (GRD).</summary>
public sealed class GridTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Zones =
        """
        <TZN A="1" B="Low"><PDV A="0001" B="100"/></TZN>
        <TZN A="2" B="High"><PDV A="0001" B="200"/><PDV A="0006" B="7"/></TZN>
        <TZN A="3" B="Template"><PDV A="0001" B="0"/><PDV A="0006" B="0"/></TZN>
        """;

    private const string Type1Grid = """<GRD A="47.000000000" B="8.000000000" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" H="6" I="1"/>""";

    private const string Type2Grid = """<GRD A="47.000000000" B="8.000000000" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" H="48" I="2" J="3"/>""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Type_1_cells_name_treatment_zones()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 2, 1, 2, 2, 1]);
        var task = set.TaskData.Tasks[0];

        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(task.Grids[0], Ct));

        Assert.Empty(cells.Diagnostics);
        Assert.Equal(2, cells.Rows);
        Assert.Equal(3, cells.Columns);
        Assert.Same(task, cells.Task);
        Assert.Equal((byte)2, cells.GetZoneCode(0, 1));
        Assert.Equal((byte)2, cells.GetZoneCode(1, 0));
        Assert.Equal((byte)1, cells.GetZoneCode(1, 2));
        Assert.Same(task.TreatmentZones[1], cells.GetZone(0, 1));
        Assert.Equal([(0x0001, 200), (0x0006, 7)], cells.GetValues(0, 1).Select(v => (v.Variable.Ddi.Value, v.Value)));
        Assert.Same(task.TreatmentZones[0].ProcessDataVariables[0], cells.GetValues(0, 0)[0].Variable);
    }

    [Fact]
    public async Task Type_2_cells_hold_a_value_for_each_template_variable()
    {
        var set = await LoadAsync(Zones, Type2Grid, Type2Content((r, c, i) => (r * 100) + (c * 10) + i - 50));
        var task = set.TaskData.Tasks[0];

        var cells = Assert.IsType<ValueGridCells>(await set.ReadGridCellsAsync(task.Grids[0], Ct));

        Assert.Empty(cells.Diagnostics);
        Assert.Same(task.TreatmentZones[2], cells.TemplateZone);
        Assert.Equal(task.TreatmentZones[2].ProcessDataVariables, cells.Variables);
        Assert.Equal(1 * 100 + 2 * 10 + 1 - 50, cells.GetValue(1, 2, 1));
        Assert.Equal(-50, cells.GetValue(0, 0, 0));
        Assert.Equal([(0x0001, 60), (0x0006, 61)], cells.GetValues(1, 1).Select(v => (v.Variable.Ddi.Value, v.Value)));
    }

    [Fact]
    public async Task Cell_bounds_count_from_the_south_west_corner()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 1, 1, 1, 1, 1]);
        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));

        var bounds = cells.GetBounds(1, 2);

        Assert.Equal(47.0001, bounds.South, 9);
        Assert.Equal(8.0004, bounds.West, 9);
        Assert.Equal(47.0002, bounds.North, 9);
        Assert.Equal(8.0006, bounds.East, 9);
    }

    [Theory]
    [InlineData(47.00005, 8.0001, 0, 0)]
    [InlineData(47.00015, 8.0005, 1, 2)]
    [InlineData(47.0, 8.0, 0, 0)]
    [InlineData(46.99999, 8.0001, -1, -1)]
    [InlineData(47.00021, 8.0001, -1, -1)]
    [InlineData(47.00005, 7.99999, -1, -1)]
    [InlineData(47.00005, 8.00061, -1, -1)]
    public async Task The_cell_under_a_position_is_found(double latitude, double longitude, int row, int column)
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 1, 1, 1, 1, 1]);
        var cells = await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct);

        var found = cells.TryGetCell(new GeoPosition(latitude, longitude), out var foundRow, out var foundColumn);

        Assert.Equal(row >= 0, found);
        Assert.Equal(found ? (row, column) : (0, 0), (foundRow, foundColumn));
    }

    [Fact]
    public async Task A_position_on_an_inner_edge_lies_in_the_cell_north_or_east_of_it_and_the_outer_edge_in_the_grid()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 1, 1, 1, 1, 1]);
        var cells = await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct);
        var inner = cells.GetBounds(1, 1);
        var outer = cells.GetBounds(1, 2);

        Assert.True(cells.TryGetCell(new GeoPosition(inner.South, inner.West), out var row, out var column));
        Assert.Equal((1, 1), (row, column));
        Assert.True(cells.TryGetCell(new GeoPosition(outer.North, outer.East), out row, out column));
        Assert.Equal((1, 2), (row, column));
    }

    [Fact]
    public async Task The_cell_found_is_the_one_whose_bounds_hold_the_position_despite_rounding()
    {
        // From this corner, dividing by the cell size alone puts the edge of row 3 in row 2.
        var grid = """<GRD A="-58.501720942" B="-58.501720942" C="0.1" D="0.1" E="10" F="10" G="GRD00001" H="100" I="1"/>""";
        var set = await LoadAsync(Zones, grid, [.. Enumerable.Repeat((byte)1, 100)]);
        var cells = await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct);

        for (var row = 0; row < 10; row++)
        {
            for (var column = 0; column < 10; column++)
            {
                var bounds = cells.GetBounds(row, column);
                foreach (var position in new[] { new GeoPosition(bounds.South, bounds.West), new GeoPosition((bounds.South + bounds.North) / 2, bounds.East) })
                {
                    Assert.True(cells.TryGetCell(position, out var foundRow, out var foundColumn));
                    var found = cells.GetBounds(foundRow, foundColumn);
                    Assert.InRange(position.Latitude, found.South, found.North);
                    Assert.InRange(position.Longitude, found.West, found.East);
                }

                Assert.True(cells.TryGetCell(new GeoPosition(bounds.South, bounds.West), out var r, out var c));
                Assert.Equal((row, column), (r, c));
            }
        }
    }

    [Fact]
    public async Task The_zone_under_a_position_is_found_as_grids_md_shows_it()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 1, 1, 1, 2, 1]);
        GridCells cells = await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct);
        IsoTreatmentZone? zone = null;

        // As grids.md shows it.
        if (cells is ZoneGridCells zones && zones.TryGetCell(new GeoPosition(47.00015, 8.0003), out var row, out var column))
        {
            zone = zones.GetZone(row, column);
        }

        Assert.Same(set.TaskData.Tasks[0].TreatmentZones[1], zone);
    }

    [Fact]
    public async Task No_cell_is_found_in_a_grid_whose_cells_have_no_size()
    {
        var grid = """<GRD A="47" B="8" C="0" D="0.0002" E="3" F="2" G="GRD00001" H="6" I="1"/>""";
        var set = await LoadAsync(Zones, grid, [1, 1, 1, 1, 1, 1]);
        var cells = await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct);

        Assert.False(cells.TryGetCell(new GeoPosition(47, 8), out var row, out var column));
        Assert.Equal((0, 0), (row, column));
    }

    [Theory]
    [InlineData(double.NaN, 8.0001)]
    [InlineData(47.00005, double.PositiveInfinity)]
    public async Task No_cell_is_found_for_a_position_that_is_not_a_number(double latitude, double longitude)
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 1, 1, 1, 1, 1]);
        var cells = await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct);

        Assert.False(cells.TryGetCell(new GeoPosition { Latitude = latitude, Longitude = longitude }, out _, out _));
    }

    [Fact]
    public async Task Neighbouring_cells_share_their_edges()
    {
        var grid = """<GRD A="-58.501720942" B="8" C="0.1" D="0.0002" E="3" F="10" G="GRD00001" H="30" I="1"/>""";
        var set = await LoadAsync(Zones, grid, [.. Enumerable.Repeat((byte)1, 30)]);
        var cells = await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct);

        for (var row = 0; row + 1 < cells.Rows; row++)
        {
            Assert.Equal(cells.GetBounds(row, 0).North, cells.GetBounds(row + 1, 0).South);
        }
    }

    [Fact]
    public async Task Cells_outside_the_grid_are_refused()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 1, 1, 1, 1, 1]);
        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => cells.GetZoneCode(2, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => cells.GetZone(0, 3));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => cells.GetBounds(-1, 0));
        _ = Assert.Throws<ArgumentException>(() => cells.SetZone(0, 0, 9));
        Assert.Equal((byte)1, cells.GetZoneCode(0, 0));
    }

    [Fact]
    public async Task Type_2_values_must_match_the_template_variables()
    {
        var set = await LoadAsync(Zones, Type2Grid, Type2Content((_, _, _) => 0));
        var cells = Assert.IsType<ValueGridCells>(await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));

        _ = Assert.Throws<ArgumentException>(() => cells.SetValues(0, 0, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => cells.GetValue(0, 0, 2));
    }

    [Fact]
    public async Task Type_1_cells_see_zones_added_or_removed_after_reading()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 2, 1, 2, 2, 1]);
        var task = set.TaskData.Tasks[0];
        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(task.Grids[0], Ct));

        task.TreatmentZones.Add(Zone(7, 700));
        cells.SetZone(0, 0, 7);
        _ = task.TreatmentZones.Remove(task.TreatmentZones[1]);

        Assert.Equal([700], cells.GetValues(0, 0).Select(v => v.Value));
        Assert.Null(cells.GetZone(0, 1));
        Assert.Empty(cells.Diagnostics);
        _ = Assert.Throws<ArgumentException>(() => cells.SetZone(0, 1, 2));
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
    }

    [Fact]
    public async Task Cells_naming_a_missing_zone_are_kept_and_reported_once_per_code()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 9, 9, 8, 1, 9]);

        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));

        Assert.Equal(2, cells.Diagnostics.Count);
        Assert.All(cells.Diagnostics, d => Assert.Equal(IsoXmlDiagnostics.GridCellZoneMissing, d.Descriptor));
        Assert.Contains("3 cells name the treatment zone 9", cells.Diagnostics[1].Message, StringComparison.Ordinal);
        Assert.Contains("row 0, column 1", cells.Diagnostics[1].Message, StringComparison.Ordinal);
        Assert.Equal((byte)9, cells.GetZoneCode(0, 1));
        Assert.Null(cells.GetZone(0, 1));
        Assert.Empty(cells.GetValues(0, 1));
    }

    [Fact]
    public async Task A_type_1_code_of_several_zones_names_none_of_them()
    {
        var set = await LoadAsync(Zones + """<TZN A="1" B="Again"/><TZN A="1" B="Third"/>""", Type1Grid, [1, 2, 1, 1, 1, 1]);

        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));

        var diagnostic = Assert.Single(cells.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.DuplicateTreatmentZoneCode, diagnostic.Descriptor);
        Assert.Equal((byte)1, cells.GetZoneCode(0, 0));
        Assert.Null(cells.GetZone(0, 0));
        Assert.Empty(cells.GetValues(0, 0));
        Assert.Equal("High", cells.GetZone(0, 1)!.Designator);
        _ = Assert.Throws<ArgumentException>(() => cells.SetZone(0, 1, 1));
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
        for (var column = 0; column < 3; column++)
        {
            cells.SetZone(0, column, 2);
            cells.SetZone(1, column, 3);
        }

        set.SetGridCells(cells);
    }

    [Fact]
    public async Task A_type_2_template_code_of_several_zones_is_refused()
    {
        var set = await LoadAsync(Zones + """<TZN A="3"><PDV A="0001" B="0"/><PDV A="0006" B="0"/></TZN>""", Type2Grid, Type2Content((_, _, _) => 0));
        var (created, task) = NewSet();
        task.TreatmentZones.Add(Zone(3, 0, 0));

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));
        _ = Assert.Throws<ArgumentException>(() => created.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 3)));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(0)]
    public async Task A_file_too_short_for_its_cells_is_refused(int size)
    {
        var set = await LoadAsync(Zones, Type1Grid, new byte[size]);

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));

        Assert.Contains("need 6", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_longer_than_its_cells_gives_the_cells_and_an_error()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 2, 1, 2, 2, 1, 9, 9]);
        var grid = set.TaskData.Tasks[0].Grids[0];

        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(grid, Ct));

        var diagnostic = Assert.Single(cells.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.GridFileTooLong, diagnostic.Descriptor);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("the 2 bytes after them are not read", diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal((byte)1, cells.GetZoneCode(1, 2));
        set.SetGridCells(cells);
        Assert.Equal(6u, grid.FileLength);
    }

    [Theory]
    [InlineData("""I="3" """)]
    [InlineData("""I="2" """)]
    [InlineData("""I="2" J="4" """)]
    [InlineData("""I="2" J="9" """)]
    public async Task A_grid_whose_cells_cannot_be_understood_is_refused(string typeAttributes)
    {
        var zones = Zones + """<TZN A="4"/>""";
        var grid = """<GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" """ + typeAttributes + "/>";
        var set = await LoadAsync(zones, grid, new byte[6]);

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));
    }

    [Fact]
    public async Task A_missing_grid_file_is_refused()
    {
        var set = await LoadAsync(Zones, Type1Grid, null);

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));
    }

    [Fact]
    public async Task Created_cells_are_written_saved_and_read_back()
    {
        var (set, task) = NewSet();
        var grid = NewGrid(IsoGridType.Type2, 3);

        var cells = set.CreateValueGridCells(task, grid);
        Assert.Empty(task.Grids);
        Assert.Equal(0, cells.GetValue(1, 2, 1));
        cells.SetValues(0, 0, 150, -1);
        cells.SetValues(1, 2, int.MaxValue, int.MinValue);
        set.SetGridCells(cells);

        Assert.Same(grid, Assert.Single(task.Grids));
        Assert.Equal("GRD00001", grid.FileName);
        Assert.Equal(48u, grid.FileLength);
        Assert.Equal(48, set.Files.Find("GRD00001.BIN")!.Length);

        var store = new MemoryTaskDataStore();
        var save = await set.SaveAsync(store, cancellationToken: Ct);
        Assert.Empty(save.Diagnostics);
        var bytes = store.GetFile("GRD00001.BIN");
        Assert.Equal(150, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(0, 4)));
        Assert.Equal(-1, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4, 4)));

        var reloaded = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        var read = await reloaded.ReadGridCellsAsync(reloaded.TaskData.Tasks[0].Grids[0], Ct);
        Assert.Equal([150, -1], read.GetValues(0, 0).Select(v => v.Value));
        Assert.Equal([int.MaxValue, int.MinValue], read.GetValues(1, 2).Select(v => v.Value));
        Assert.Equal([0, 0], read.GetValues(1, 1).Select(v => v.Value));
    }

    [Fact]
    public async Task Read_cells_can_be_changed_and_written_back()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 2, 1, 2, 2, 1]);
        var grid = set.TaskData.Tasks[0].Grids[0];
        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(grid, Ct));

        cells.SetZone(0, 0, 3);
        set.SetGridCells(cells);

        Assert.Equal("GRD00001", grid.FileName);
        Assert.Single(set.TaskData.Tasks[0].Grids);
        var again = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(grid, Ct));
        Assert.Equal((byte)3, again.GetZoneCode(0, 0));
        Assert.Equal((byte)2, again.GetZoneCode(0, 1));
    }

    [Fact]
    public async Task Changing_cells_does_not_change_the_set_until_written()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 2, 1, 2, 2, 1]);
        var grid = set.TaskData.Tasks[0].Grids[0];
        var cells = Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(grid, Ct));

        cells.SetZone(0, 0, 3);

        Assert.Equal((byte)1, Assert.IsType<ZoneGridCells>(await set.ReadGridCellsAsync(grid, Ct)).GetZoneCode(0, 0));
    }

    [Fact]
    public void A_task_can_have_only_one_grid()
    {
        var (set, task) = NewSet();
        var first = set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 3));
        set.SetGridCells(first);

        _ = Assert.Throws<InvalidOperationException>(() => set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 3)));
        var again = set.CreateValueGridCells(task, task.Grids[0]);
        set.SetGridCells(again);
        Assert.Single(task.Grids);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("GRD00007")]
    public async Task New_cells_can_be_stored_again_after_a_change(string? fileName)
    {
        var (set, task) = NewSet();
        var grid = NewGrid(IsoGridType.Type2, 3);
        if (fileName is not null)
        {
            grid.FileName = fileName;
        }

        var cells = set.CreateValueGridCells(task, grid);
        cells.SetValues(0, 0, 150, 1);
        set.SetGridCells(cells);
        cells.SetValues(0, 0, 175, 1);
        set.SetGridCells(cells);

        Assert.Single(set.Files, f => f.Name.EndsWith(".BIN", StringComparison.Ordinal));
        var read = Assert.IsType<ValueGridCells>(await set.ReadGridCellsAsync(grid, Ct));
        Assert.Equal(175, read.GetValue(0, 0, 0));
    }

    [Fact]
    public async Task A_removed_grid_s_file_is_reported_until_it_is_removed_too()
    {
        var (set, task) = NewSet();
        var grid = NewGrid(IsoGridType.Type2, 3);
        set.SetGridCells(set.CreateValueGridCells(task, grid));
        Assert.DoesNotContain((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, IsFileNotNamed);

        _ = task.Grids.Remove(grid);
        var left = Assert.Single((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, IsFileNotNamed);
        Assert.Contains("GRD00001.BIN", left.Message, StringComparison.Ordinal);
        Assert.Equal(DiagnosticSeverity.Warning, left.Severity);

        Assert.True(set.Files.Remove(grid.FileName + ".BIN"));
        Assert.DoesNotContain((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, IsFileNotNamed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("<ISO11783_TaskData")]
    public async Task No_file_is_reported_while_an_external_file_is_not_read(string? externalContent)
    {
        const string Root = """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + """<XFR A="TSK00001" B="1"/></ISO11783_TaskData>"""));
        if (externalContent is not null)
        {
            store.SetFile("TSK00001.XML", Encoding.UTF8.GetBytes(externalContent));
        }

        store.SetFile("GRD00001.BIN", [1]);
        store.SetFile("TLG00001.BIN", [1]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        Assert.DoesNotContain((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, IsFileNotNamed);
    }

    [Fact]
    public async Task A_file_an_attached_file_names_is_not_reported()
    {
        var (set, _) = NewSet();
        set.TaskData.AttachedFiles.Add(new IsoAttachedFile
        {
            FileNameWithExtension = "grd00009.bin", Preserve = IsoAttachedFilePreserve.NotRequired, ManufacturerGln = "",
            FileType = 1,
        });
        set.Files.Set("GRD00009.BIN", [1]);

        Assert.DoesNotContain((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, IsFileNotNamed);
    }

    [Fact]
    public void Stored_cells_still_do_not_replace_a_file_that_is_not_the_grid_s_own()
    {
        var (set, task) = NewSet();
        var cells = set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 3));
        set.SetGridCells(cells);
        set.Files.Set("GRD00002.BIN", [1]);

        cells.Grid.FileName = "GRD00002";

        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
    }

    [Fact]
    public async Task Only_files_named_as_grids_TimeLogs_or_point_files_are_reported()
    {
        var (set, _) = NewSet();
        foreach (var name in new[] { "TLG00002.XML", "tlg00002.bin", "PNT00003.BIN", "GRD1.BIN", "GRD00004.XML", "NOTES.TXT", "PNT0000A.BIN" })
        {
            set.Files.Set(name, [1]);
        }

        var reported = (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics.Where(IsFileNotNamed).Select(d => d.Message);

        Assert.Equal(3, reported.Count());
        Assert.Contains(reported, m => m.Contains("'TLG00002.XML'", StringComparison.Ordinal));
        Assert.Contains(reported, m => m.Contains("'tlg00002.bin'", StringComparison.Ordinal));
        Assert.Contains(reported, m => m.Contains("'PNT00003.BIN'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_new_grid_gets_the_next_free_file_name()
    {
        var (set, task) = NewSet();
        var other = new IsoTask { Id = IsoId.Parse("TSK-2"), Status = IsoTaskStatus.Planned };
        other.Grids.Add(new IsoGrid { FileName = "GRD00001", Type = IsoGridType.Type1 });
        set.TaskData.Tasks.Add(other);

        var cells = set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 3));
        set.SetGridCells(cells);

        Assert.Equal("GRD00002", task.Grids[0].FileName);
    }

    [Fact]
    public void Cells_whose_grid_changed_are_not_written()
    {
        var (set, task) = NewSet();
        var grid = NewGrid(IsoGridType.Type2, 3);
        var cells = set.CreateValueGridCells(task, grid);

        grid.MaximumRow = 3;
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
        grid.MaximumRow = 2;
        grid.TreatmentZoneCode = 2;
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
        grid.TreatmentZoneCode = 3;
        task.TreatmentZones[2].ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(7), Value = 0 });
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));

        Assert.Empty(task.Grids);
        Assert.Empty(set.Files);
    }

    [Fact]
    public void Type_1_cells_must_name_zones_the_task_has_when_written()
    {
        var (set, task) = NewSet();
        var cells = set.CreateZoneGridCells(task, NewGrid(IsoGridType.Type1));

        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
        for (var row = 0; row < cells.Rows; row++)
        {
            for (var column = 0; column < cells.Columns; column++)
            {
                cells.SetZone(row, column, 1);
            }
        }

        task.TreatmentZones.RemoveAt(0);
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
        Assert.Empty(task.Grids);
    }

    [Fact]
    public void Type_2_cells_are_not_written_when_their_template_zone_was_removed_or_shadowed()
    {
        var (set, task) = NewSet();
        var cells = set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 3));

        var template = task.TreatmentZones[2];
        task.TreatmentZones.Add(Zone(3, 0, 0));
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
        task.TreatmentZones.RemoveAt(3);
        _ = task.TreatmentZones.Remove(template);
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));

        Assert.Empty(task.Grids);
        Assert.Empty(set.Files);
    }

    [Theory]
    [InlineData("GRD00001")]
    [InlineData("TLG00001")]
    [InlineData("grd00001")]
    public void A_given_file_name_must_not_belong_to_another_element(string name)
    {
        var (set, task) = NewSet();
        var other = new IsoTask { Id = IsoId.Parse("TSK-2"), Status = IsoTaskStatus.Planned };
        other.Grids.Add(new IsoGrid { FileName = "GRD00001", Type = IsoGridType.Type1 });
        other.TimeLogs.Add(new IsoTimeLog { FileName = "TLG00001", Type = IsoTimeLogType.Binary });
        set.TaskData.Tasks.Add(other);
        var grid = NewGrid(IsoGridType.Type2, 3);
        grid.FileName = name;
        var cells = set.CreateValueGridCells(task, grid);

        var ex = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));

        Assert.Contains("belongs to", ex.Message, StringComparison.Ordinal);
        Assert.Empty(task.Grids);
        Assert.Empty(set.Files);
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("A:B")]
    [InlineData("A/B")]
    public void A_given_file_name_must_be_usable(string name)
    {
        var (set, task) = NewSet();
        var grid = NewGrid(IsoGridType.Type2, 3);
        grid.FileName = name;
        var cells = set.CreateValueGridCells(task, grid);

        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));

        Assert.Equal(name, grid.FileName);
        Assert.Empty(set.Files);
    }

    [Fact]
    public async Task A_new_grid_does_not_take_over_a_file_of_the_set()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes($"""{Root}<TSK A="TSK1" G="1">{Zones}</TSK></ISO11783_TaskData>"""));
        store.SetFile("GRD00001.BIN", [1, 2, 3]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        var task = set.TaskData.Tasks[0];
        var grid = NewGrid(IsoGridType.Type2, 3);
        grid.FileName = "GRD00001";

        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(set.CreateValueGridCells(task, grid)));
        grid.FileName = string.Empty;
        set.SetGridCells(set.CreateValueGridCells(task, grid));

        Assert.Equal("GRD00002", grid.FileName);
        Assert.Equal(3, set.Files.Find("GRD00001.BIN")!.Length);
    }

    [Fact]
    public async Task A_renamed_grid_does_not_take_over_a_file_of_the_set()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes($"""{Root}<TSK A="TSK1" G="1">{Zones}{Type1Grid}</TSK></ISO11783_TaskData>"""));
        store.SetFile("GRD00001.BIN", [1, 1, 1, 1, 1, 1]);
        store.SetFile("GRD00005.BIN", [9]);
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        var grid = set.TaskData.Tasks[0].Grids[0];
        var cells = await set.ReadGridCellsAsync(grid, Ct);

        grid.FileName = "GRD00005";
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(cells));
        grid.FileName = "GRD00006";
        set.SetGridCells(cells);

        Assert.Equal(1, set.Files.Find("GRD00005.BIN")!.Length);
        Assert.Equal(6, set.Files.Find("GRD00006.BIN")!.Length);
    }

    [Fact]
    public async Task A_grid_without_its_size_or_position_is_refused()
    {
        var set = await LoadAsync(Zones, """<GRD A="47" B="8" C="0.0001" D="0.0002" F="2" G="GRD00001" I="1"/>""", []);
        var (created, task) = NewSet();

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(set.TaskData.Tasks[0].Grids[0], Ct));
        _ = Assert.Throws<ArgumentException>(() => created.CreateZoneGridCells(task, new IsoGrid { Type = IsoGridType.Type1 }));
    }

    [Fact]
    public async Task A_grid_without_a_file_name_is_a_problem_of_the_data()
    {
        var set = await LoadAsync(Zones, """<GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" H="6" I="1"/>""", [0, 0, 0, 0, 0, 0]);
        var grid = set.TaskData.Tasks[0].Grids[0];

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.ReadGridCellsAsync(grid, Ct));

        Assert.Equal("The grid has no file name.", ex.Message);
        Assert.Equal("ISO11783_TaskData/TSK[0]/GRD[0]", ex.Location!.ElementPath);
    }

    [Fact]
    public async Task The_size_of_a_grid_is_known_before_reading_it()
    {
        var set = await LoadAsync(Zones, Type1Grid, [0, 0, 0, 0, 0, 0]);
        var grid = set.TaskData.Tasks[0].Grids[0];

        // As grids.md shows it.
        var file = set.Files.Find(grid.FileName + ".BIN");
        var tooLarge = file?.Length > 5;

        Assert.True(tooLarge);
        Assert.False(set.Files.Find(grid.FileName + ".BIN")?.Length > 6);
    }

    [Fact]
    public async Task The_area_of_a_grid_is_known_from_its_layout_and_from_its_cells()
    {
        var set = await LoadAsync(Zones, Type1Grid, [0, 0, 0, 0, 0, 0]);
        var grid = set.TaskData.Tasks[0].Grids[0];

        // As grids.md shows it.
        var south = grid.MinimumNorthPosition;
        var west = grid.MinimumEastPosition;
        var north = south + (grid.MaximumRow * grid.CellNorthSize);
        var east = west + (grid.MaximumColumn * grid.CellEastSize);
        var usable = north > south && east > west;   // false if the cells have no size or the grid no rows or columns

        var cells = await set.ReadGridCellsAsync(grid, Ct);
        var (cellsSouth, cellsWest, _, _) = cells.GetBounds(0, 0);
        var (_, _, cellsNorth, cellsEast) = cells.GetBounds(cells.Rows - 1, cells.Columns - 1);

        Assert.True(usable);
        Assert.Equal((cellsSouth, cellsWest), (south, west));
        Assert.Equal(cellsNorth, north, 1e-12);
        Assert.Equal(cellsEast, east, 1e-12);
        Assert.Equal((47.0, 8.0), (south, west));
        Assert.NotEqual(north - south, east - west);

        var incomplete = (await LoadAsync(Zones, """<GRD A="47" B="8" C="0.0001" D="0.0002" F="2" G="GRD00001" I="1"/>""", [])).TaskData.Tasks[0].Grids[0];
        Assert.False(incomplete.MinimumNorthPosition + (incomplete.MaximumRow * incomplete.CellNorthSize) > incomplete.MinimumNorthPosition
            && incomplete.MinimumEastPosition + (incomplete.MaximumColumn * incomplete.CellEastSize) > incomplete.MinimumEastPosition);
    }

    [Fact]
    public void Cells_are_created_only_for_a_grid_that_can_be_understood()
    {
        var (set, task) = NewSet();

        _ = Assert.Throws<ArgumentException>(() => set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2)));
        _ = Assert.Throws<ArgumentException>(() => set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 9)));
        _ = Assert.Throws<ArgumentException>(() => set.CreateZoneGridCells(task, NewGrid((IsoGridType)3)));
        _ = Assert.Throws<ArgumentException>(() => set.CreateZoneGridCells(task, NewGrid(IsoGridType.Type2, 3)));
        _ = Assert.Throws<ArgumentException>(() => set.CreateValueGridCells(task, NewGrid(IsoGridType.Type1)));
        _ = Assert.Throws<ArgumentException>(() => set.CreateZoneGridCells(new IsoTask(), NewGrid(IsoGridType.Type1)));
        var foreign = new IsoTask();
        var grid = NewGrid(IsoGridType.Type1);
        foreign.Grids.Add(grid);
        _ = Assert.Throws<ArgumentException>(() => set.CreateZoneGridCells(task, grid));
    }

    [Fact]
    public void Cells_of_another_set_are_refused()
    {
        var (set, task) = NewSet();
        var (other, _) = NewSet();
        var cells = set.CreateValueGridCells(task, NewGrid(IsoGridType.Type2, 3));

        _ = Assert.Throws<ArgumentException>(() => other.SetGridCells(cells));
    }

    private static bool IsFileNotNamed(Diagnostic diagnostic) => diagnostic.Descriptor == IsoXmlDiagnostics.FileNotNamed;

    private static (TaskDataSet Set, IsoTask Task) NewSet()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "Test";
        set.TaskData.ManagementSoftwareVersion = "1";
        var task = new IsoTask { Id = IsoId.Parse("TSK-1"), Status = IsoTaskStatus.Planned };
        task.TreatmentZones.Add(Zone(1, 100));
        task.TreatmentZones.Add(Zone(2, 200));
        task.TreatmentZones.Add(Zone(3, 0, 0));
        set.TaskData.Tasks.Add(task);
        return (set, task);
    }

    private static IsoTreatmentZone Zone(byte code, params int[] values)
    {
        var zone = new IsoTreatmentZone { Code = code };
        for (var i = 0; i < values.Length; i++)
        {
            zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi((ushort)(i + 1)), Value = values[i] });
        }

        return zone;
    }

    private static IsoGrid NewGrid(IsoGridType type, byte? zone = null) => new()
    {
        MinimumNorthPosition = 47,
        MinimumEastPosition = 8,
        CellNorthSize = 0.0001,
        CellEastSize = 0.0002,
        MaximumColumn = 3,
        MaximumRow = 2,
        Type = type,
        TreatmentZoneCode = zone,
    };

    private static byte[] Type2Content(Func<int, int, int, int> value)
    {
        var bytes = new byte[2 * 3 * 2 * 4];
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                for (var i = 0; i < 2; i++)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((((row * 3) + column) * 8) + (i * 4)), value(row, column, i));
                }
            }
        }

        return bytes;
    }

    [Fact]
    public void Cells_created_twice_for_one_new_grid_can_both_be_stored()
    {
        var (set, task) = NewSet();
        var grid = NewGrid(IsoGridType.Type2, 3);
        var first = set.CreateValueGridCells(task, grid);
        var second = set.CreateValueGridCells(task, grid);

        set.SetGridCells(first);
        set.SetGridCells(second);

        Assert.Same(grid, Assert.Single(task.Grids));
    }

    [Fact]
    public async Task A_removed_grid_keeps_its_file_and_another_grid_cannot_take_it()
    {
        var set = await LoadAsync(Zones, Type1Grid, [1, 2, 1, 2, 2, 1]);
        var task = set.TaskData.Tasks[0];
        var grid = task.Grids[0];
        task.Grids.Remove(grid);
        var other = new IsoGrid
        {
            MinimumNorthPosition = 47, MinimumEastPosition = 8, CellNorthSize = 0.0001, CellEastSize = 0.0002,
            MaximumColumn = 3, MaximumRow = 2, FileName = "GRD00001", Type = IsoGridType.Type1,
        };

        var refused = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(Filled(set.CreateZoneGridCells(task, other))));
        Assert.Contains("Files.Remove(\"GRD00001.BIN\")", refused.Message, StringComparison.Ordinal);
        set.SetGridCells(Filled(set.CreateZoneGridCells(task, grid)));

        Assert.Same(grid, Assert.Single(task.Grids));
        Assert.Equal(6, set.Files.Find("GRD00001.BIN")!.Length);

        // Neither renaming, nor adding the other grid to the task first, nor removing and adding the file again gives
        // the file to a grid that did not have it.
        task.Grids.Remove(grid);
        task.Grids.Add(other);
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(Filled(set.CreateZoneGridCells(task, other))));
        task.Grids.Remove(other);
        task.Grids.Add(grid);
        set.Files.Set("GRD00005.BIN", [9]);
        grid.FileName = "GRD00005";
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(Filled(set.CreateZoneGridCells(task, grid))));
        grid.FileName = "GRD00001";
        set.Files.Remove("GRD00001.BIN");
        set.Files.Set("GRD00001.BIN", [7]);
        _ = Assert.Throws<InvalidOperationException>(() => set.SetGridCells(Filled(set.CreateZoneGridCells(task, grid))));

        static ZoneGridCells Filled(ZoneGridCells cells)
        {
            for (var row = 0; row < cells.Rows; row++)
            {
                for (var column = 0; column < cells.Columns; column++)
                {
                    cells.SetZone(row, column, 2);
                }
            }

            return cells;
        }
    }

    private static async Task<TaskDataSet> LoadAsync(string zones, string grid, byte[]? content)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes($"""{Root}<TSK A="TSK1" G="1">{zones}{grid}</TSK></ISO11783_TaskData>"""));
        if (content is not null)
        {
            store.SetFile("GRD00001.BIN", content);
        }

        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }
}
