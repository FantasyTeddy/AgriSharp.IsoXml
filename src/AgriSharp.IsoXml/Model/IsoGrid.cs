using System;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A grid of a task (<c>GRD</c>): a raster of cells over the field, for example application rates. Its cells are stored in
/// the binary file <c>GRDnnnnn.BIN</c>, which is in <see cref="TaskDataSet.Files"/>. Read and write the cells with
/// <see cref="TaskDataSet.ReadGridCellsAsync"/>, <see cref="TaskDataSet.CreateZoneGridCells"/>,
/// <see cref="TaskDataSet.CreateValueGridCells"/> and <see cref="TaskDataSet.SetGridCells"/>.
/// </summary>
/// <remarks>
/// ISO 11783-10 (Annex D.27): positions are WGS84; a task has at most one grid; each grid has its own binary file,
/// whose name is unique in the task data set.
/// </remarks>
[IsoElement("GRD")]
public sealed partial class IsoGrid : IsoElement, IStatesFileLength
{
    /// <summary>The latitude of the grid's south-west corner, in degrees. ISO: GRD.A <c>GridMinimumNorthPosition</c>.</summary>
    [IsoAttr("A", Required = true, FractionDigits = 9, Min = -90.0, Max = 90.0)]
    public partial double MinimumNorthPosition { get; set; }

    /// <summary>The longitude of the grid's south-west corner, in degrees. ISO: GRD.B <c>GridMinimumEastPosition</c>.</summary>
    [IsoAttr("B", Required = true, FractionDigits = 9, Min = -180.0, Max = 180.0)]
    public partial double MinimumEastPosition { get; set; }

    /// <summary>The height of a cell, in degrees of latitude. ISO: GRD.C <c>GridCellNorthSize</c>.</summary>
    [IsoAttr("C", Required = true, Min = 0.0, Max = 1.0)]
    public partial double CellNorthSize { get; set; }

    /// <summary>The width of a cell, in degrees of longitude. ISO: GRD.D <c>GridCellEastSize</c>.</summary>
    [IsoAttr("D", Required = true, Min = 0.0, Max = 1.0)]
    public partial double CellEastSize { get; set; }

    /// <summary>The number of columns (a count, not the last index). ISO: GRD.E <c>GridMaximumColumn</c>.</summary>
    [IsoAttr("E", Required = true, Min = 0, Max = 4294967295)]
    public partial uint MaximumColumn { get; set; }

    /// <summary>The number of rows (a count, not the last index). ISO: GRD.F <c>GridMaximumRow</c>.</summary>
    [IsoAttr("F", Required = true, Min = 0, Max = 4294967295)]
    public partial uint MaximumRow { get; set; }

    /// <summary>
    /// The name of the grid's binary file without extension, e.g. <c>GRD00001</c> for <c>GRD00001.BIN</c>.
    /// ISO: GRD.G <c>Filename</c>.
    /// </summary>
    [IsoAttr("G", Required = true, MaxLength = 8, Pattern = "GRD[0-9][0-9][0-9][0-9][0-9]", CollapseWhiteSpace = true)]
    public partial string FileName { get; set; }

    /// <summary>
    /// The length of the binary file in bytes. Saving sets it to the file's actual length if it is present.
    /// ISO: GRD.H <c>Filelength</c>.
    /// </summary>
    [IsoAttr("H", Min = 0, Max = 4294967294)]
    public partial uint? FileLength { get; set; }

    /// <summary>What a cell holds. ISO: GRD.I <c>GridType</c>.</summary>
    [IsoAttr("I", Required = true)]
    public partial IsoGridType Type { get; set; }

    /// <summary>
    /// For grid type 2, the treatment zone whose process data the cells hold. ISO: GRD.J <c>TreatmentZoneCode</c>.
    /// </summary>
    [IsoAttr("J", Min = 0, Max = 254)]
    public partial byte? TreatmentZoneCode { get; set; }

    /// <summary>
    /// Lays the grid over <paramref name="bounds"/> with square cells of <paramref name="cellSize"/> metres: sets the
    /// south-west corner, the cell size in degrees and the number of rows and columns. The grid starts at the box's
    /// south-west corner and has as many rows and columns as it takes to cover the box, so that it reaches past its
    /// northern and eastern edge by less than a cell; e.g.
    /// <c>grid.SetLayout((await set.ReadRegionAsync(partfield)).GetBounds().Value, 10)</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A cell's size in metres holds at the box's middle latitude (<see cref="GeoMeasure.MetresPerDegreeNorth"/>,
    /// <see cref="GeoMeasure.MetresPerDegreeEast"/>); the grid stores it in degrees, so its cells are a little
    /// narrower towards the pole and wider towards the equator. The corner is rounded down to the 9 decimals the grid
    /// is saved with, so that the saved grid still covers the box, as <see cref="Grids.GridCells.TryGetCell"/> finds
    /// cells. The standard does not say how to lay out a grid; this layout is the library's.
    /// </para>
    /// <para>
    /// Only the layout changes; the type, the treatment zone code and the file name stay. Set the layout before
    /// creating the cells: cells read or created before no longer fit the grid.
    /// </para>
    /// </remarks>
    /// <param name="bounds">The box to cover, e.g. a field's from <see cref="GeoRegion.GetBounds"/>.</param>
    /// <param name="cellSize">The width and height of a cell in metres.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="bounds"/> is not a box on the earth with its southern edge not north of its northern edge and
    /// its western edge not east of its eastern edge, or spans more than 180 degrees of longitude, as the box of a
    /// region across the 180th meridian does (such a grid is not supported).
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cellSize"/> is not positive and finite, a cell would be larger than the grid's 1 degree, or
    /// the box would need more rows or columns than a grid can have.
    /// </exception>
    public void SetLayout(GeoBounds bounds, double cellSize)
    {
        if (!(cellSize > 0) || double.IsInfinity(cellSize))
        {
            throw new ArgumentOutOfRangeException(
                nameof(cellSize), cellSize, "A cell size is a positive number of metres.");
        }

        var (south, west) = CheckedCorner(bounds);
        var middle = (bounds.South + bounds.North) / 2;
        var north = cellSize / GeoMeasure.MetresPerDegreeNorth(middle);
        var east = cellSize / GeoMeasure.MetresPerDegreeEast(middle);
        if (!(north <= 1 && east <= 1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(cellSize), cellSize, "A grid's cell is at most 1 degree in size.");
        }

        if (CellsToCover(south, bounds.North, north) is not { } rows
            || CellsToCover(west, bounds.East, east) is not { } columns)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cellSize), cellSize, "The box needs more rows or columns than a grid can have.");
        }

        ApplyLayout(south, west, north, east, rows, columns);
    }

    /// <summary>
    /// Lays the grid over <paramref name="bounds"/> in <paramref name="rows"/> rows and <paramref name="columns"/>
    /// columns of equal size: sets the south-west corner, the cell size in degrees and the number of rows and columns.
    /// The grid starts at the box's south-west corner and ends at its north-east corner.
    /// </summary>
    /// <remarks>
    /// The corner is rounded down to the 9 decimals the grid is saved with, and the cells are sized from there, so
    /// that the saved grid still covers the box, as <see cref="Grids.GridCells.TryGetCell"/> finds cells. The
    /// standard does not say how to lay out a grid; this layout is the library's. Only the layout changes; the type,
    /// the treatment zone code and the file name stay. Set the layout before creating the cells: cells read or created
    /// before no longer fit the grid.
    /// </remarks>
    /// <param name="bounds">The box to cover, e.g. a field's from <see cref="GeoRegion.GetBounds"/>.</param>
    /// <param name="rows">The number of rows, at least 1.</param>
    /// <param name="columns">The number of columns, at least 1.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="bounds"/> is not a box on the earth with its southern edge south of its northern edge and its
    /// western edge west of its eastern edge, or spans more than 180 degrees of longitude, as the box of a region
    /// across the 180th meridian does (such a grid is not supported).
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rows"/> or <paramref name="columns"/> is less than 1, or a cell would be larger than the
    /// grid's 1 degree.
    /// </exception>
    public void SetLayout(GeoBounds bounds, int rows, int columns)
    {
        if (rows < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(rows), rows, "A grid has at least one row.");
        }

        if (columns < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(columns), columns, "A grid has at least one column.");
        }

        var (south, west) = CheckedCorner(bounds);
        if (!(bounds.North > bounds.South && bounds.East > bounds.West))
        {
            throw new ArgumentException(
                "To divide a box into rows and columns, it needs a height and a width.", nameof(bounds));
        }

        var north = SizeToReach(south, bounds.North, rows);
        var east = SizeToReach(west, bounds.East, columns);
        if (!(north <= 1 && east <= 1))
        {
            throw new ArgumentOutOfRangeException(
                north > 1 ? nameof(rows) : nameof(columns), "A grid's cell is at most 1 degree in size.");
        }

        ApplyLayout(south, west, north, east, (uint)rows, (uint)columns);
    }

    // The box's south-west corner, rounded down to the 9 decimals the grid is saved with.
    private static (double South, double West) CheckedCorner(GeoBounds bounds)
    {
        if (!(bounds.South >= -90 && bounds.South <= bounds.North && bounds.North <= 90
            && bounds.West >= -180 && bounds.West <= bounds.East && bounds.East <= 180))
        {
            throw new ArgumentException(
                "The bounds are not a box on the earth from south to north and from west to east.", nameof(bounds));
        }

        // The box of a region across the 180th meridian runs the other way round the earth (GeoRegion.GetBounds).
        if (bounds.East - bounds.West > 180)
        {
            throw new ArgumentException(
                "The box spans more than 180 degrees of longitude, as that of a region across the 180th meridian does; "
                + "a grid across the 180th meridian is not supported.",
                nameof(bounds));
        }

        return (Floor9(bounds.South), Floor9(bounds.West));

        // Down from the value's 15 digits, and once more if those rounded it up past a ninth decimal.
        static double Floor9(double value)
        {
            var floor = Math.Floor(DecimalOf.Double(value) * 1_000_000_000m) / 1_000_000_000m;
            return (double)floor > value ? (double)(floor - 0.000_000_001m) : (double)floor;
        }
    }

    // The cells from start it takes to reach end, at least 1, or null if more than a grid can have. A cell less is
    // taken only if its last edge, as the grid's cells compute it, still reaches end, and one more if the division
    // rounded the count down. A box of whole cells gets no extra cell, so unlike SizeToReach this keeps no margin.
    private static uint? CellsToCover(double start, double end, double cell)
    {
        var cells = Math.Max(1, Math.Ceiling((end - start) / cell));
        if (cells > 1 && start + ((cells - 1) * cell) >= end)
        {
            cells--;
        }

        while (cells <= uint.MaxValue && start + (cells * cell) < end)
        {
            cells++;
        }

        return cells <= uint.MaxValue ? (uint)cells : null;
    }

    // The size of count equal cells from start to a little past end (see Past), made a little larger if rounding
    // leaves their last edge short.
    private static double SizeToReach(double start, double end, int count)
    {
        var target = Past(start, end);
        var size = (target - start) / count;
        while (start + (count * size) < target)
        {
            size = NextUp(size);
        }

        return size;
    }

    // A few units in the last place past end, so that the grid still covers the box when a reader gets the corner or
    // the cell size one unit in the last place off, as .NET Framework parses some numbers. The units are those of the
    // largest of start, end and the extent, which is the largest of a box across 0.
    private static double Past(double start, double end)
    {
        var magnitude = Math.Max(Math.Max(Math.Abs(start), Math.Abs(end)), end - start);
        return end + (4 * (NextUp(magnitude) - magnitude));
    }

    private static double NextUp(double value) =>
        BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(value) + 1);

    private void ApplyLayout(double south, double west, double north, double east, uint rows, uint columns)
    {
        MinimumNorthPosition = south;
        MinimumEastPosition = west;
        CellNorthSize = north;
        CellEastSize = east;
        MaximumRow = rows;
        MaximumColumn = columns;
    }
}

/// <summary>What the cells of a grid hold (GRD.I <c>GridType</c>).</summary>
public enum IsoGridType : byte
{
    /// <summary>Grid type 1: each cell holds a treatment zone code.</summary>
    Type1 = 1,

    /// <summary>Grid type 2: each cell holds a value for each process data variable of the grid's treatment zone.</summary>
    Type2 = 2,
}
