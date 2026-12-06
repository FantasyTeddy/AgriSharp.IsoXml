using System;

namespace AgriSharp.IsoXml.Serialization;

// The attributes in this file describe how the hand-written model maps to ISOXML.
// They drive the serializer generator, and they will drive the structural validation rules
// and the XSD coverage test. They are internal: the mapping is not part of the public API.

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
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
internal sealed class IsoAttrAttribute(string name) : Attribute
{
    /// <summary>The XML attribute name, e.g. <c>A</c>.</summary>
    public string Name { get; } = name;

    /// <summary>Whether the standard requires the attribute.</summary>
    public bool Required { get; set; }

    /// <summary>The first version in which the attribute exists.</summary>
    public IsoVersion Since { get; set; } = IsoVersion.V3;

    /// <summary>The maximum length of a string value, or 0 if there is none.</summary>
    public int MaxLength { get; set; }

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
}

/// <summary>Maps a partial <see cref="Model.IsoList{T}"/> property to child elements of the list's element type.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
internal sealed class IsoChildAttribute : Attribute
{
}

/// <summary>Marks an enumeration member that was introduced in a later version.</summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
internal sealed class IsoSinceAttribute(IsoVersion version) : Attribute
{
    /// <summary>The first version in which the value exists.</summary>
    public IsoVersion Version { get; } = version;
}
