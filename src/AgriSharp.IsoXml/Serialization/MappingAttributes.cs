using System;

namespace AgriSharp.IsoXml.Serialization;

// The attributes in this file describe how the hand-written model maps to ISOXML.
// They drive the serializer generator, which also emits the structural checks and the version
// conversion from them, and the schema coverage test compares them with the XSD. They are
// internal: the mapping is not part of the public API.

/// <summary>Marks a model class as the ISOXML element with the given code.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class IsoElementAttribute(string code) : Attribute
{
    /// <summary>The XML name, e.g. <c>TSK</c>.</summary>
    public string Code { get; } = code;

    /// <summary>The first version in which the element exists.</summary>
    public IsoVersion Since { get; set; } = IsoVersion.V3;
}

/// <summary>Maps a partial property to an XML attribute.</summary>
/// <remarks>
/// <para>How a property represents its attribute's value:</para>
/// <list type="number">
/// <item><description>
/// Its type is a dedicated type, from .NET or the library, when one holds every value of the attribute exactly (enums,
/// <see cref="Model.IsoDateTime"/>, <see cref="Model.IsoDdi"/>, <see cref="Model.IsoName"/>, <see cref="Model.IsoId"/>;
/// a <see cref="TimeSpan"/> for a duration in whole seconds or milliseconds, see <see cref="TimeUnit"/>; a UTC <see
/// cref="DateTime"/> for a GPS date); otherwise it is the plain number in the unit of the file, never converted (a
/// length in millimetres stays a whole number of millimetres). The one exception is <c>xs:decimal</c>: it is a <see
/// cref="double"/>, rounded to <see cref="FractionDigits"/> when written if it has one. The library's own types hold
/// only values of their schema pattern (an ID; a structure label of 7 to 39 bytes, the version 4 range); their
/// constructors throw for others.
/// </description></item>
/// <item><description>
/// The setter throws for a value that the attribute's XML type can never express: NaN or infinity, an ID of another
/// element type, a character that XML cannot hold, a fraction of the unit of a duration (or a negative duration if the
/// type is unsigned), a GPS date with a time of day.
/// </description></item>
/// <item><description>
/// A value that the XML type can express but the schema restricts (a version, range or length) is accepted when it is
/// set, and is reported when the set is saved.
/// </description></item>
/// </list>
/// <para>
/// Binary files follow rules 1 and 2. Values that are decimals in XML (latitude, longitude, dilutions of precision,
/// accuracies) are doubles there too, rounded to the file's resolution when written; and, as one more exception, the
/// time and the GPS time of a TimeLog record are cut to whole milliseconds (a fixed GPS time in the header must be
/// whole milliseconds, as in XML). Binary files are written in one pass, so a value the schema restricts is refused
/// when it is written (TimeLog headers and writers, point files) instead of being reported later; values read from them
/// are reported as diagnostics.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
internal sealed class IsoAttrAttribute(string name) : Attribute
{
    /// <summary>The XML attribute name, e.g. <c>A</c>.</summary>
    public string Name { get; } = name;

    /// <summary>Whether the standard requires the attribute.</summary>
    public bool Required { get; set; }

    /// <summary>The first version in which the attribute exists.</summary>
    public IsoVersion Since { get; set; } = IsoVersion.V3;

    /// <summary>
    /// The maximum length of a string value in characters (the schema's <c>maxLength</c> or <c>length</c>), or 0 if there is
    /// none. Not checked when <see cref="Pattern"/> is set, which fixes the length itself.
    /// </summary>
    public int MaxLength { get; set; }

    /// <summary>
    /// The schema's <c>minInclusive</c>, in the unit of the file (for an enumeration its number, for a duration the
    /// number of its <see cref="TimeUnit"/>, for a GPS date its days), or NaN if there is none.
    /// </summary>
    public double Min { get; set; } = double.NaN;

    /// <summary>The schema's <c>maxInclusive</c>, like <see cref="Min"/>, or NaN if there is none.</summary>
    public double Max { get; set; } = double.NaN;

    /// <summary>The schema's <c>pattern</c> of a string value (whole value), or <see langword="null"/>.</summary>
    public string? Pattern { get; set; }

    /// <summary>
    /// Whether the schema's type collapses white space before the <see cref="Pattern"/> applies (an <c>xs:ID</c>): leading
    /// and trailing white space is ignored and runs of it count as one space.
    /// </summary>
    public bool CollapseWhiteSpace { get; set; }

    /// <summary>
    /// For a <see cref="double"/> that maps an <c>xs:decimal</c>: the XSD's <c>fractionDigits</c>, to which the value is
    /// rounded when written. -1 (the default) writes the shortest text that reads back as the same value.
    /// </summary>
    public int FractionDigits { get; set; } = -1;

    /// <summary>
    /// The first version in which the XSD also allows the empty string, or 0 if it never does (the point attributes of
    /// version 4: an empty value says that a binary point file holds the value). An empty value is kept as such:
    /// the property is <see langword="null"/>, nothing is reported, and it is written back empty. Such a property is
    /// nullable even if the attribute is required. Its setter first calls the element's
    /// <c>private bool GuardEmptyValue(string attribute, bool settingNull)</c>, which must exist, and returns if it
    /// gives <see langword="true"/>.
    /// </summary>
    public IsoVersion EmptySince { get; set; }

    /// <summary>
    /// The <see cref="FractionDigits"/> of an <c>xs:decimal</c> for which the XSD gives none. The value is read and
    /// written without exponent, as an <c>xs:decimal</c>, with up to 28 fraction digits; like every decimal it keeps 15
    /// significant digits, the precision of a double.
    /// </summary>
    public const int AnyFractionDigits = 28;

    /// <summary>
    /// For a <see cref="TimeSpan"/> or a <see cref="DateTime"/>: the unit of the number the file holds. A duration must be
    /// a whole number of units, a GPS date a UTC date without time of day; the setter throws for others.
    /// </summary>
    public IsoTimeUnit TimeUnit { get; set; }

    /// <summary>
    /// For a <see cref="TimeSpan"/>: whether the XSD type is signed (<c>xs:long</c>), so that a negative value can be
    /// written; for an unsigned type the setter throws for one.
    /// </summary>
    public bool Signed { get; set; }
}

/// <summary>The unit in which the file holds a <see cref="TimeSpan"/> or a GPS date.</summary>
internal enum IsoTimeUnit
{
    /// <summary>Not a <see cref="TimeSpan"/>.</summary>
    None,

    /// <summary>Whole seconds.</summary>
    Seconds,

    /// <summary>Whole milliseconds.</summary>
    Milliseconds,

    /// <summary>For a <see cref="DateTime"/>: a GPS date, the whole days since 1980-01-01.</summary>
    DaysSince1980,
}

/// <summary>Maps a partial <see cref="Model.IsoList{T}"/> property to child elements of the list's element type.</summary>
/// <remarks>
/// The counts are those the schema's content model enforces, not the child's own <c>minOccurs</c> and <c>maxOccurs</c>:
/// in a repeated choice those do not bind.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
internal sealed class IsoChildAttribute : Attribute
{
    /// <summary>The fewest children of this kind the schema allows.</summary>
    public int Min { get; set; }

    /// <summary>The most children of this kind the schema allows, or -1 for any number.</summary>
    public int Max { get; set; } = -1;

    /// <summary>The fewest in version 3, if it differs from <see cref="Min"/>; otherwise -1.</summary>
    public int MinV3 { get; set; } = -1;

    /// <summary>The most in version 3, if it differs from <see cref="Max"/>; otherwise -1.</summary>
    public int MaxV3 { get; set; } = -1;
}

/// <summary>Marks an enumeration member that a later version no longer has.</summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
internal sealed class IsoUntilAttribute(IsoVersion version) : Attribute
{
    /// <summary>The last version in which the value exists.</summary>
    public IsoVersion Version { get; } = version;
}

/// <summary>
/// Lists values of an enumeration that the schema defines as reserved: they are defined, so reading them reports
/// nothing, but they have no member.
/// </summary>
[AttributeUsage(AttributeTargets.Enum, Inherited = false)]
internal sealed class IsoReservedValuesAttribute(params int[] values) : Attribute
{
    /// <summary>The reserved values.</summary>
    public int[] Values { get; } = values;
}

/// <summary>Marks an enumeration member that was introduced in a later version.</summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
internal sealed class IsoSinceAttribute(IsoVersion version) : Attribute
{
    /// <summary>The first version in which the value exists.</summary>
    public IsoVersion Version { get; } = version;
}
