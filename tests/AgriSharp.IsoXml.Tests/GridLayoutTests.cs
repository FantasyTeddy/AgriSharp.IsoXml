using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Laying a grid over a box: the box of a region, and the two layouts.</summary>
public class GridLayoutTests
{
    private const string Root4 =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static readonly GeoBounds Field = new(47.5, 8.5, 47.51, 8.52);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Cells_of_the_size_asked_cover_the_box_from_its_south_west_corner()
    {
        var grid = new IsoGrid { Type = IsoGridType.Type2, TreatmentZoneCode = 1, FileName = "GRD00001" };

        grid.SetLayout(Field, 10);

        var middle = (Field.South + Field.North) / 2;
        Assert.Equal(47.5, grid.MinimumNorthPosition);
        Assert.Equal(8.5, grid.MinimumEastPosition);
        Assert.Equal(10, grid.CellNorthSize * GeoMeasure.MetresPerDegreeNorth(middle), 9);
        Assert.Equal(10, grid.CellEastSize * GeoMeasure.MetresPerDegreeEast(middle), 9);
        Assert.Equal(112u, grid.MaximumRow);       // 0.01° north is 1,111.8 m at 47.505°
        Assert.Equal(151u, grid.MaximumColumn);    // 0.02° east is 1,506.8 m
        AssertCoversWithLessThanACellOver(grid, Field);
        Assert.Equal(IsoGridType.Type2, grid.Type);
        Assert.Equal((byte)1, grid.TreatmentZoneCode);
        Assert.Equal("GRD00001", grid.FileName);
    }

    [Fact]
    public void A_box_of_whole_cells_takes_no_extra_row_or_column()
    {
        // A box exactly 100 m × 60 m at its own middle latitude.
        double south = 47.5, west = 8.5, north = 47.5, east = 8.5;
        for (var i = 0; i < 5; i++)
        {
            var middle = (south + north) / 2;
            north = south + (100 / GeoMeasure.MetresPerDegreeNorth(middle));
            east = west + (60 / GeoMeasure.MetresPerDegreeEast(middle));
        }

        var grid = new IsoGrid();
        grid.SetLayout(new GeoBounds(south, west, north, east), 10);

        Assert.Equal(10u, grid.MaximumRow);
        Assert.Equal(6u, grid.MaximumColumn);
    }

    [Fact]
    public void Rows_and_columns_divide_the_box_evenly()
    {
        var grid = new IsoGrid();

        grid.SetLayout(Field, 4, 5);

        Assert.Equal(4u, grid.MaximumRow);
        Assert.Equal(5u, grid.MaximumColumn);
        Assert.Equal(0.0025, grid.CellNorthSize, 12);
        Assert.Equal(0.004, grid.CellEastSize, 12);
        Assert.Equal(Field.North, grid.MinimumNorthPosition + (4 * grid.CellNorthSize), 12);
        Assert.Equal(Field.East, grid.MinimumEastPosition + (5 * grid.CellEastSize), 12);
    }

    [Theory]
    [InlineData(47.1234567894, 8.9876543219, 47.123456789, 8.987654321)]
    [InlineData(-33.0000000001, -70.0000000004, -33.000000001, -70.000000001)]
    [InlineData(47.5, 8.5, 47.5, 8.5)]
    [InlineData(47.12345678999999, 8.5, 47.123456789, 8.5)]          // 15 digits would round it up to 47.12345679
    [InlineData(-33.00000000000001, -70.00000000000001, -33.000000001, -70.000000001)]
    public void The_corner_is_rounded_down_to_the_saved_decimals(
        double south, double west, double corner, double cornerEast)
    {
        var bounds = new GeoBounds(south, west, south + 0.001, west + 0.001);
        var byCells = new IsoGrid();
        var byCount = new IsoGrid();

        byCells.SetLayout(bounds, 10);
        byCount.SetLayout(bounds, 3, 3);

        foreach (var grid in new[] { byCells, byCount })
        {
            Assert.Equal(corner, grid.MinimumNorthPosition);
            Assert.Equal(cornerEast, grid.MinimumEastPosition);
            AssertCoversWithLessThanACellOver(grid, bounds);
        }
    }

    [Theory]
    [InlineData(47.5, 8.5, 47.5, 8.52)]
    [InlineData(47.5, 8.5, 47.51, 8.5)]
    [InlineData(47.5, 8.5, 47.5, 8.5)]
    public void A_box_without_height_or_width_cannot_be_divided(double south, double west, double north, double east) =>
        Assert.Throws<ArgumentException>("bounds", () => new IsoGrid().SetLayout(new GeoBounds(south, west, north, east), 2, 2));

    // The promise of both layouts: after saving and loading, every corner of the box lies in a cell.
    [Theory]
    [InlineData(47.5, 8.5, 47.501, 8.502)]
    [InlineData(-33.9, -70.7, -33.899, -70.698)]
    [InlineData(0.0001, -0.0013, 0.0011, 0.0003)]
    [InlineData(47.12345678999999, 8.98765432199999, 47.12445678999999, 8.98965432199999)]
    [InlineData(64.1, -21.95, 64.1007, -21.9479)]
    public async Task The_saved_grid_covers_the_box(double south, double west, double north, double east)
    {
        var bounds = new GeoBounds(south, west, north, east);
        foreach (var layout in new Action<IsoGrid>[] { g => g.SetLayout(bounds, 10), g => g.SetLayout(bounds, 7, 9) })
        {
            var cells = await SaveAndReadAsync(layout);

            foreach (var corner in new[]
            {
                new GeoPosition(south, west), new GeoPosition(south, east),
                new GeoPosition(north, west), new GeoPosition(north, east),
            })
            {
                Assert.True(cells.TryGetCell(corner, out _, out _), $"{corner} is outside the grid.");
            }
        }
    }

    [Fact]
    public void Random_boxes_are_covered_to_the_last_edge()
    {
        var random = new Random(7);
        for (var i = 0; i < 20_000; i++)
        {
            var south = (random.NextDouble() * 170) - 85;
            var west = (random.NextDouble() * 350) - 175;
            var bounds = new GeoBounds(south, west, south + (random.NextDouble() * 0.01), west + (random.NextDouble() * 0.01));
            var byCells = new IsoGrid();
            var byCount = new IsoGrid();

            byCells.SetLayout(bounds, 1 + (random.NextDouble() * 50));
            if (bounds.North > bounds.South && bounds.East > bounds.West)
            {
                byCount.SetLayout(bounds, random.Next(1, 200), random.Next(1, 200));
            }
            else
            {
                byCount = byCells;
            }

            foreach (var grid in new[] { byCells, byCount })
            {
                Assert.True(grid.MinimumNorthPosition <= bounds.South && grid.MinimumEastPosition <= bounds.West);
                Assert.True(grid.MinimumNorthPosition + (grid.MaximumRow * grid.CellNorthSize) >= bounds.North);
                Assert.True(grid.MinimumEastPosition + (grid.MaximumColumn * grid.CellEastSize) >= bounds.East);
                Assert.True(grid.MinimumNorthPosition + ((grid.MaximumRow - 1) * grid.CellNorthSize) < bounds.North
                    || grid.MaximumRow == 1);
            }
        }
    }

    [Theory]
    [InlineData(-31.54655377, -0.073426659, -31.542553769999998, 0.02552313873932583, 27)]
    [InlineData(3.71571676, 0.032591703, 3.71971676, 0.11339338592798952, 33)]
    public void A_box_of_almost_whole_cells_is_covered_to_its_last_edge(
        double south, double west, double north, double east, double cellSize)
    {
        var bounds = new GeoBounds(south, west, north, east);
        var grid = new IsoGrid();

        grid.SetLayout(bounds, cellSize);

        AssertCoversWithLessThanACellOver(grid, bounds);
    }

    [Fact]
    public void Rows_and_columns_still_cover_the_box_when_read_one_unit_in_the_last_place_off()
    {
        // .NET Framework parses some numbers one unit in the last place off; the corner one unit lower and the cells
        // one unit smaller is the case that could leave the box's edge outside. Half the boxes cross 0, where the
        // extent is larger than either edge.
        var random = new Random(11);
        for (var i = 0; i < 40_000; i++)
        {
            var acrossZero = i % 2 == 1;
            var size = acrossZero ? 0.01 + (random.NextDouble() * 0.98) : 0.000_001 + (random.NextDouble() * 0.01);
            var south = acrossZero ? -random.NextDouble() * size : (random.NextDouble() * 170) - 85;
            var west = acrossZero ? -random.NextDouble() * size : (random.NextDouble() * 350) - 175;
            var bounds = new GeoBounds(south, west, south + size, west + size);
            var grid = new IsoGrid();
            grid.SetLayout(bounds, random.Next(1, acrossZero ? 4 : 200), random.Next(1, acrossZero ? 4 : 200));

            var minimumNorth = Lower(grid.MinimumNorthPosition);
            var minimumEast = Lower(grid.MinimumEastPosition);
            Assert.True(minimumNorth + (grid.MaximumRow * Lower(grid.CellNorthSize)) >= bounds.North);
            Assert.True(minimumEast + (grid.MaximumColumn * Lower(grid.CellEastSize)) >= bounds.East);
        }

        static double Lower(double value) => value == 0
            ? -double.Epsilon
            : BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(value) + (value > 0 ? -1 : 1));
    }

    [Fact]
    public void A_point_gets_one_cell()
    {
        var grid = new IsoGrid();
        grid.SetLayout(new GeoBounds(47.5, 8.5, 47.5, 8.5), 10);

        Assert.Equal(1u, grid.MaximumRow);
        Assert.Equal(1u, grid.MaximumColumn);
    }

    [Fact]
    public void A_box_of_half_the_earth_is_laid_out()
    {
        var grid = new IsoGrid();

        grid.SetLayout(new GeoBounds(0, -90, 0.5, 90), 1, 360);

        Assert.Equal((360u, -90.0), (grid.MaximumColumn, grid.MinimumEastPosition));
    }

    [Theory]
    [InlineData(47.51, 8.5, 47.5, 8.52)]
    [InlineData(47.5, 8.52, 47.51, 8.5)]
    [InlineData(-91, 8.5, 47.5, 8.52)]
    [InlineData(47.5, 8.5, 90.5, 8.52)]
    [InlineData(47.5, -181, 47.51, 8.52)]
    [InlineData(47.5, 8.5, 47.51, 180.5)]
    [InlineData(double.NaN, 8.5, 47.51, 8.52)]
    [InlineData(-17, -179.99, -16.9, 179.99)] // a field across the 180th meridian, as GeoRegion.GetBounds gives it
    [InlineData(0, -90, 0.5, 90.000001)]
    public void A_box_that_is_not_one_on_the_earth_is_refused(double south, double west, double north, double east)
    {
        var bounds = new GeoBounds(south, west, north, east);

        _ = Assert.Throws<ArgumentException>("bounds", () => new IsoGrid().SetLayout(bounds, 10));
        _ = Assert.Throws<ArgumentException>("bounds", () => new IsoGrid().SetLayout(bounds, 2, 2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(200_000)]     // more than 1 degree
    [InlineData(0.000001)]    // more rows than a grid can have
    public void A_cell_size_that_gives_no_grid_is_refused(double cellSize)
    {
        var grid = new IsoGrid();

        _ = Assert.Throws<ArgumentOutOfRangeException>(
            nameof(cellSize), () => grid.SetLayout(new GeoBounds(47, 8, 48, 9), cellSize));
        Assert.Equal(0u, grid.MaximumRow);
    }

    [Theory]
    [InlineData(0, 3, "rows")]
    [InlineData(3, 0, "columns")]
    [InlineData(1, 3, "rows")]     // 2 degrees in one row
    public void Rows_and_columns_that_give_no_grid_are_refused(int rows, int columns, string parameter) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            parameter, () => new IsoGrid().SetLayout(new GeoBounds(46, 8, 48, 9), rows, columns));

    [Fact]
    public async Task A_region_gives_the_box_of_its_outer_rings()
    {
        const string ring1 = """<LSG A="1"><PNT A="2" C="47.5" D="8.5"/><PNT A="2" C="47.5" D="8.51"/><PNT A="2" C="47.51" D="8.505"/></LSG>""";
        const string ring2 = """<LSG A="1"><PNT A="2" C="47.52" D="8.49"/><PNT A="2" C="47.52" D="8.52"/><PNT A="2" C="47.53" D="8.5"/></LSG>""";
        const string hole = """<LSG A="2"><PNT A="2" C="47.40" D="8.0"/><PNT A="2" C="47.40" D="8.001"/><PNT A="2" C="47.401" D="8.0"/></LSG>""";
        var set = await LoadAsync($"""<PFD A="PFD1" C="F" D="1"><PLN A="1">{ring1}{hole}</PLN><PLN A="1">{ring2}</PLN></PFD>""");

        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);

        Assert.Equal(new GeoBounds(47.5, 8.49, 47.53, 8.52), region.GetBounds());
    }

    [Fact]
    public async Task A_region_without_outer_rings_has_no_box()
    {
        var set = await LoadAsync("""<PFD A="PFD1" C="F" D="1"/>""");

        var region = await set.ReadRegionAsync(set.TaskData.Partfields[0], Ct);

        Assert.Null(region.GetBounds());
    }

    [Fact]
    public void A_cell_s_bounds_are_a_box()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Designator = "T", Status = IsoTaskStatus.Planned };
        var zone = new IsoTreatmentZone { Code = 1 };
        zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(1), Value = 0 });
        task.TreatmentZones.Add(zone);
        set.TaskData.Tasks.Add(task);
        var grid = new IsoGrid { Type = IsoGridType.Type2, TreatmentZoneCode = 1 };
        grid.SetLayout(Field, 4, 5);

        var cells = set.CreateValueGridCells(task, grid);
        GeoBounds first = cells.GetBounds(0, 0);
        GeoBounds last = cells.GetBounds(3, 4);

        Assert.Equal(Field.South, first.South);
        Assert.Equal(Field.West, first.West);
        Assert.Equal(Field.North, last.North, 12);
        Assert.Equal(Field.East, last.East, 12);
    }

    private static async Task<AgriSharp.IsoXml.Grids.GridCells> SaveAndReadAsync(Action<IsoGrid> layout)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Designator = "T", Status = IsoTaskStatus.Planned };
        var zone = new IsoTreatmentZone { Code = 1 };
        zone.ProcessDataVariables.Add(new IsoProcessDataVariable { Ddi = new IsoDdi(1), Value = 0 });
        task.TreatmentZones.Add(zone);
        set.TaskData.Tasks.Add(task);
        var grid = new IsoGrid { Type = IsoGridType.Type2, TreatmentZoneCode = 1 };
        layout(grid);
        set.SetGridCells(set.CreateValueGridCells(task, grid));

        var store = new MemoryTaskDataStore();
        _ = await set.SaveAsync(store, cancellationToken: Ct);
        var reloaded = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        return await reloaded.ReadGridCellsAsync(reloaded.TaskData.Tasks[0].Grids[0], Ct);
    }

    private static void AssertCoversWithLessThanACellOver(IsoGrid grid, GeoBounds bounds)
    {
        var north = grid.MinimumNorthPosition + (grid.MaximumRow * grid.CellNorthSize);
        var east = grid.MinimumEastPosition + (grid.MaximumColumn * grid.CellEastSize);
        Assert.True(grid.MinimumNorthPosition <= bounds.South && grid.MinimumEastPosition <= bounds.West);
        Assert.True(north >= bounds.North && north - bounds.North < grid.CellNorthSize);
        Assert.True(east >= bounds.East && east - bounds.East < grid.CellEastSize);
    }

    private static async Task<TaskDataSet> LoadAsync(string content)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root4 + content + "</ISO11783_TaskData>"));
        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }
}
