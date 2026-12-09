using System;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A point (<c>PNT</c>): a position, e.g. a flag or a vertex of a line string. In version 4 a point may instead stand
/// for all points of a binary point file (<see cref="IsPointFile"/>).
/// </summary>
/// <remarks>
/// <para>
/// A point that names a binary point file (<see cref="FileName"/>, <c>PNTnnnnn.BIN</c>) may write attributes empty
/// (<c>C=""</c>; the schema allows this from version 4), and the property is then <see langword="null"/>. According
/// to the implementations we know, each empty attribute is a value the file holds for every point, and each attribute
/// with a value applies to all points of the file. Read the points of a line string or partfield with
/// <see cref="TaskDataSet.ReadPointsAsync"/> (e.g. <c>set.ReadPointsAsync(lineString.Points)</c>), or the file alone
/// with <see cref="TaskDataSet.ReadPointFileAsync"/>; write one with <see cref="TaskDataSet.SetPointFile"/>.
/// </para>
/// <para>
/// An empty value is read and written as it is. While the point names a file, setting a property the file holds
/// to <see langword="null"/> leaves it empty and setting a value is refused: change the file with
/// <see cref="TaskDataSet.SetPointFile"/>, or set <see cref="FileName"/> to <see langword="null"/> first. Otherwise
/// setting a property replaces an empty value; a point without a file whose latitude or longitude is still empty has
/// no position until they are set.
/// </para>
/// </remarks>
[IsoElement("PNT")]
public sealed partial class IsoPoint : IsoElement, IIsoIdentifiable, IIsoDesignated, IStatesFileLength
{
    /// <summary>
    /// What the point is; <see langword="null"/> if it is missing or, for a point file, held by the file.
    /// ISO: PNT.A <c>PointType</c>.
    /// </summary>
    [IsoAttr("A", Required = true, EmptySince = IsoVersion.V4)]
    public partial IsoPointType? Type { get; set; }

    /// <summary>The name. ISO: PNT.B <c>PointDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>
    /// The latitude in degrees, −90 to 90; <see langword="null"/> if it is missing or, for a point file, held by the file.
    /// ISO: PNT.C <c>PointNorth</c>.
    /// </summary>
    [IsoAttr("C", Required = true, FractionDigits = 9, EmptySince = IsoVersion.V4, Min = -90.0, Max = 90.0)]
    public partial double? Latitude { get; set; }

    /// <summary>
    /// The longitude in degrees, −180 to 180; <see langword="null"/> if it is missing or, for a point file, held by the
    /// file. ISO: PNT.D <c>PointEast</c>.
    /// </summary>
    [IsoAttr("D", Required = true, FractionDigits = 9, EmptySince = IsoVersion.V4, Min = -180.0, Max = 180.0)]
    public partial double? Longitude { get; set; }

    /// <summary>
    /// The height, −2147483647 to 2147483647; in millimetres according to the implementations we know (the schema gives
    /// no unit). ISO: PNT.E <c>PointUp</c>.
    /// </summary>
    [IsoAttr("E", EmptySince = IsoVersion.V4, Min = -2147483647, Max = 2147483647)]
    public partial long? Height { get; set; }

    /// <summary>The colour, 0 to 254. ISO: PNT.F <c>PointColour</c>.</summary>
    /// <remarks>
    /// The schema states no meaning. isoxml-go has helpers that treat it as a colour index of the virtual terminal
    /// (ISO 11783-6); published colour tables differ for codes 232 and above. The library does not map it to a colour.
    /// </remarks>
    [IsoAttr("F", EmptySince = IsoVersion.V4, Min = 0, Max = 254)]
    public partial byte? Colour { get; set; }

    /// <summary>The ID (version 4). ISO: PNT.G <c>PointId</c>.</summary>
    [IsoAttr("G", Since = IsoVersion.V4)]
    public partial IsoId? Id { get; set; }

    /// <summary>
    /// The horizontal accuracy (version 4), 0 to 65; in metres according to the implementations we know (the schema
    /// gives no unit). ISO: PNT.H <c>PointHorizontalAccuracy</c>.
    /// </summary>
    [IsoAttr("H", Since = IsoVersion.V4, FractionDigits = IsoAttrAttribute.AnyFractionDigits, EmptySince = IsoVersion.V4, Min = 0.0, Max = 65.0)]
    public partial double? HorizontalAccuracy { get; set; }

    /// <summary>
    /// The vertical accuracy (version 4), 0 to 65; in metres according to the implementations we know (the schema gives
    /// no unit). ISO: PNT.I <c>PointVerticalAccuracy</c>.
    /// </summary>
    [IsoAttr("I", Since = IsoVersion.V4, FractionDigits = IsoAttrAttribute.AnyFractionDigits, EmptySince = IsoVersion.V4, Min = 0.0, Max = 65.0)]
    public partial double? VerticalAccuracy { get; set; }

    /// <summary>
    /// The name of the binary point file without extension (version 4), e.g. <c>PNT00001</c> for
    /// <c>PNT00001.BIN</c>; <see langword="null"/> for an ordinary point. ISO: PNT.J <c>Filename</c>.
    /// </summary>
    [IsoAttr("J", Since = IsoVersion.V4, MaxLength = 8, Pattern = "PNT([0-9]){5}")]
    public partial string? FileName { get; set; }

    /// <summary>
    /// The length of the binary point file in bytes (version 4). Saving sets it to the file's actual length if it is
    /// present. ISO: PNT.K <c>Filelength</c>.
    /// </summary>
    [IsoAttr("K", Since = IsoVersion.V4, Min = 0, Max = 4294967294)]
    public partial uint? FileLength { get; set; }

    /// <summary>
    /// Whether the point stands for the points of a binary point file (<see cref="FileName"/> is set) rather than being
    /// a point itself.
    /// </summary>
    public bool IsPointFile => FileName is { Length: > 0 };

    /// <summary>
    /// For a point file, the values its file holds for each point: the attributes the point writes empty. The values
    /// it does not hold are the point's own and apply to all points. <see cref="PointFileFields.None"/> if the point
    /// names no file, or names one but writes no attribute empty (what the file holds is then unknown). Set by
    /// <see cref="TaskDataSet.SetPointFile"/>; setting <see cref="FileName"/> to <see langword="null"/> makes it
    /// <see cref="PointFileFields.None"/>.
    /// </summary>
    public PointFileFields FileFields => IsPointFile ? Geometry.PointFileFormat.FieldsOf(this) : PointFileFields.None;

    /// <summary>Whether an attribute is written empty: for a point file, a value the file holds.</summary>
    internal bool IsEmpty(string attribute) => GetRawValue(attribute) is { Length: 0 };

    /// <summary>Makes an attribute empty; its property must be <see langword="null"/>.</summary>
    internal void SetEmpty(string attribute) => SetRawValue(attribute, string.Empty);

    /// <summary>
    /// Keeps an attribute that a binary point file holds: setting <see langword="null"/> leaves it, setting a value is
    /// refused, as only <see cref="TaskDataSet.SetPointFile"/> changes the file with it.
    /// </summary>
    /// <returns>Whether the setter has nothing more to do.</returns>
    private bool GuardEmptyValue(string attribute, bool settingNull)
    {
        if (!IsPointFile || !IsEmpty(attribute))
        {
            return false;
        }

        return settingNull
            ? true
            : throw new InvalidOperationException(
                $"PNT.{attribute} is held by the point file '{FileName}.BIN'; change it with TaskDataSet.SetPointFile, or set FileName to null first.");
    }
}

/// <summary>What a point is (PNT.A <c>PointType</c>); the names are the schema's.</summary>
public enum IsoPointType : byte
{
    /// <summary>A flag.</summary>
    Flag = 1,

    /// <summary>Something else.</summary>
    Other = 2,

    /// <summary>A field access.</summary>
    [IsoSince(IsoVersion.V4)]
    FieldAccess = 3,

    /// <summary>A storage.</summary>
    [IsoSince(IsoVersion.V4)]
    Storage = 4,

    /// <summary>An obstacle.</summary>
    [IsoSince(IsoVersion.V4)]
    Obstacle = 5,

    /// <summary>Guidance reference A.</summary>
    [IsoSince(IsoVersion.V4)]
    GuidanceReferenceA = 6,

    /// <summary>Guidance reference B.</summary>
    [IsoSince(IsoVersion.V4)]
    GuidanceReferenceB = 7,

    /// <summary>A guidance reference centre (<c>Guidance Reference Center</c>).</summary>
    [IsoSince(IsoVersion.V4)]
    GuidanceReferenceCenter = 8,

    /// <summary>A guidance point.</summary>
    [IsoSince(IsoVersion.V4)]
    GuidancePoint = 9,

    /// <summary>The reference point of the partfield.</summary>
    [IsoSince(IsoVersion.V4)]
    PartfieldReferencePoint = 10,

    /// <summary>The home base (<c>Homebase</c>).</summary>
    [IsoSince(IsoVersion.V4)]
    Homebase = 11,
}

/// <summary>The values a binary point file holds for each point (<see cref="IsoPoint.FileFields"/>).</summary>
/// <remarks>
/// As an argument of a diagnostic (ISOX1007, ISOX5029), a single value is worded in English as its name in lower case,
/// words separated by spaces, e.g. "horizontal accuracy".
/// </remarks>
[Flags]
public enum PointFileFields
{
    /// <summary>None: the point names no file.</summary>
    None = 0,

    /// <summary>The type (PNT.A).</summary>
    Type = 1,

    /// <summary>The latitude (PNT.C).</summary>
    Latitude = 2,

    /// <summary>The longitude (PNT.D).</summary>
    Longitude = 4,

    /// <summary>The height (PNT.E).</summary>
    Height = 8,

    /// <summary>The colour (PNT.F).</summary>
    Colour = 16,

    /// <summary>The horizontal accuracy (PNT.H).</summary>
    HorizontalAccuracy = 32,

    /// <summary>The vertical accuracy (PNT.I).</summary>
    VerticalAccuracy = 64,
}
