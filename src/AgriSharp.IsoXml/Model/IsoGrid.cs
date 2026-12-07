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
}

/// <summary>What the cells of a grid hold (GRD.I <c>GridType</c>).</summary>
public enum IsoGridType : byte
{
    /// <summary>Grid type 1: each cell holds a treatment zone code.</summary>
    Type1 = 1,

    /// <summary>Grid type 2: each cell holds a value for each process data variable of the grid's treatment zone.</summary>
    Type2 = 2,
}
