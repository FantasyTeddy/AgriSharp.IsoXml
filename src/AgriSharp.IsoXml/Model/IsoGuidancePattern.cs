using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A guidance pattern (<c>GPN</c>, version 4) with its line.</summary>
[IsoElement("GPN", Since = IsoVersion.V4)]
public sealed partial class IsoGuidancePattern : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: GPN.A <c>GuidancePatternId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: GPN.B <c>GuidancePatternDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>The kind of pattern. ISO: GPN.C <c>GuidancePatternType</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial IsoGuidancePatternType Type { get; set; }

    /// <summary>The option of a pivot pattern. ISO: GPN.D <c>GuidancePatternOptions</c>.</summary>
    [IsoAttr("D")]
    public partial IsoGuidancePatternOption? Option { get; set; }

    /// <summary>The directions in which the pattern is propagated. ISO: GPN.E <c>GuidancePatternPropagationDirection</c>.</summary>
    [IsoAttr("E")]
    public partial IsoGuidancePatternPropagationDirection? PropagationDirection { get; set; }

    /// <summary>Where the pattern is extended. ISO: GPN.F <c>GuidancePatternExtension</c>.</summary>
    [IsoAttr("F")]
    public partial IsoGuidancePatternExtension? Extension { get; set; }

    /// <summary>The heading, 0 to 360 (the schema gives no unit). ISO: GPN.G <c>GuidancePatternHeading</c>.</summary>
    [IsoAttr("G", FractionDigits = IsoAttrAttribute.AnyFractionDigits, Min = 0.0, Max = 360.0)]
    public partial double? Heading { get; set; }

    /// <summary>The radius, 0 to 4294967294 (the schema gives no unit). ISO: GPN.H <c>GuidancePatternRadius</c>.</summary>
    [IsoAttr("H", Min = 0, Max = 4294967294)]
    public partial uint? Radius { get; set; }

    /// <summary>How the positions of the pattern were obtained. ISO: GPN.I <c>GuidancePatternGNSSMethod</c>.</summary>
    [IsoAttr("I")]
    public partial IsoGnssMethod? GnssMethod { get; set; }

    /// <summary>The horizontal accuracy, 0 to 65 (the schema gives no unit). ISO: GPN.J <c>GuidancePatternHorizontalAccuracy</c>.</summary>
    [IsoAttr("J", FractionDigits = IsoAttrAttribute.AnyFractionDigits, Min = 0.0, Max = 65.0)]
    public partial double? HorizontalAccuracy { get; set; }

    /// <summary>The vertical accuracy, 0 to 65 (the schema gives no unit). ISO: GPN.K <c>GuidancePatternVerticalAccuracy</c>.</summary>
    [IsoAttr("K", FractionDigits = IsoAttrAttribute.AnyFractionDigits, Min = 0.0, Max = 65.0)]
    public partial double? VerticalAccuracy { get; set; }

    /// <summary>The base station (<c>BSN</c>). ISO: GPN.L <c>BaseStationIdRef</c>.</summary>
    [IsoAttr("L")]
    public partial Ref<IsoBaseStation>? BaseStation { get; set; }

    /// <summary>The original spatial reference system (SRID). ISO: GPN.M <c>OriginalSRID</c>.</summary>
    [IsoAttr("M", MaxLength = 32)]
    public partial string? OriginalSrid { get; set; }

    /// <summary>The number of swaths to the left, 0 to 4294967294. ISO: GPN.N <c>NumberOfSwathsLeft</c>.</summary>
    [IsoAttr("N", Min = 0, Max = 4294967294)]
    public partial uint? NumberOfSwathsLeft { get; set; }

    /// <summary>The number of swaths to the right, 0 to 4294967294. ISO: GPN.O <c>NumberOfSwathsRight</c>.</summary>
    [IsoAttr("O", Min = 0, Max = 4294967294)]
    public partial uint? NumberOfSwathsRight { get; set; }

    /// <summary>The line strings (<c>LSG</c>), the guidance line.</summary>
    [IsoChild]
    public partial IsoList<IsoLineString> LineStrings { get; }

    /// <summary>The polygons (<c>PLN</c>); the schema notes "BoundaryPolygon".</summary>
    [IsoChild]
    public partial IsoList<IsoPolygon> Polygons { get; }
}

/// <summary>The kind of an <see cref="IsoGuidancePattern"/> (GPN.C <c>GuidancePatternType</c>); the names follow the schema's labels.</summary>
public enum IsoGuidancePatternType : byte
{
    /// <summary>An AB line.</summary>
    AB = 1,

    /// <summary>An A+ line.</summary>
    APlus = 2,

    /// <summary>A curve.</summary>
    Curve = 3,

    /// <summary>A pivot.</summary>
    Pivot = 4,

    /// <summary>A spiral.</summary>
    Spiral = 5,
}

/// <summary>The option of a pivot <see cref="IsoGuidancePattern"/> (GPN.D <c>GuidancePatternOptions</c>); the names follow the schema's labels.</summary>
public enum IsoGuidancePatternOption : byte
{
    /// <summary>Clockwise.</summary>
    Clockwise = 1,

    /// <summary>Counter-clockwise.</summary>
    CounterClockwise = 2,

    /// <summary>A full circle.</summary>
    FullCircle = 3,
}

/// <summary>
/// The directions in which an <see cref="IsoGuidancePattern"/> is propagated (GPN.E
/// <c>GuidancePatternPropagationDirection</c>); the names follow the schema's labels.
/// </summary>
public enum IsoGuidancePatternPropagationDirection : byte
{
    /// <summary>Both directions.</summary>
    Both = 1,

    /// <summary>The left direction only.</summary>
    LeftOnly = 2,

    /// <summary>The right direction only.</summary>
    RightOnly = 3,

    /// <summary>No propagation.</summary>
    NoPropagation = 4,
}

/// <summary>Where an <see cref="IsoGuidancePattern"/> is extended (GPN.F <c>GuidancePatternExtension</c>); the names follow the schema's labels.</summary>
public enum IsoGuidancePatternExtension : byte
{
    /// <summary>From both the first and the last point.</summary>
    FromFirstAndLastPoint = 1,

    /// <summary>From the first point (A) only.</summary>
    FromFirstPointOnly = 2,

    /// <summary>From the last point (B) only.</summary>
    FromLastPointOnly = 3,

    /// <summary>No extensions.</summary>
    NoExtensions = 4,
}

/// <summary>
/// How the positions of an <see cref="IsoGuidancePattern"/> were obtained (GPN.I <c>GuidancePatternGNSSMethod</c>); the
/// names follow the schema's labels, 0 to 8 as in <see cref="IsoPositionStatus"/>.
/// </summary>
public enum IsoGnssMethod : byte
{
    /// <summary>No fix (the schema's "no GPS fix").</summary>
    NoGnssFix = 0,

    /// <summary>A GNSS fix.</summary>
    GnssFix = 1,

    /// <summary>A differential GNSS fix.</summary>
    DgnssFix = 2,

    /// <summary>A precise GNSS fix.</summary>
    PreciseGnss = 3,

    /// <summary>An RTK fixed integer solution.</summary>
    RtkFixedInteger = 4,

    /// <summary>An RTK float solution.</summary>
    RtkFloat = 5,

    /// <summary>Estimated by dead reckoning (the schema's "Est (DR) mode").</summary>
    DeadReckoning = 6,

    /// <summary>Entered manually.</summary>
    ManualInput = 7,

    /// <summary>Simulated.</summary>
    Simulated = 8,

    /// <summary>Generated on a desktop.</summary>
    DesktopGenerated = 16,

    /// <summary>Another method.</summary>
    Other = 17,
}
