namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// The catalog of built-in diagnostics. IDs are grouped by check level:
/// <c>ISOX1xxx</c> structure, <c>ISOX2xxx</c> references, <c>ISOX3xxx</c> semantics,
/// <c>ISOX4xxx</c> compatibility.
/// </summary>
public static class IsoXmlDiagnostics
{
    /// <summary>ISOX1001: an attribute value cannot be parsed as its type. The raw text is kept.</summary>
    public static DiagnosticDescriptor InvalidAttributeValue { get; } = new(
        "ISOX1001",
        "Invalid attribute value",
        "The value '{0}' of attribute {1}.{2} is not a valid {3}; the original text is kept",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>ISOX1002: an enumeration value that the standard does not define. The value is kept.</summary>
    public static DiagnosticDescriptor UndefinedEnumValue { get; } = new(
        "ISOX1002",
        "Undefined enumeration value",
        "The value '{0}' of attribute {1}.{2} is not defined by the standard; it is kept as is",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Structure);

    /// <summary>ISOX1003: an attribute that the standard does not define, e.g. proprietary data. It is preserved.</summary>
    public static DiagnosticDescriptor UnknownAttribute { get; } = new(
        "ISOX1003",
        "Unknown attribute",
        "Unknown attribute '{0}' on element {1} is preserved",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Structure);

    /// <summary>ISOX1004: an element that the standard does not define here, e.g. proprietary data. It is preserved.</summary>
    public static DiagnosticDescriptor UnknownElement { get; } = new(
        "ISOX1004",
        "Unknown element",
        "Unknown element '{0}' in {1} is preserved",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Structure);

    /// <summary>ISOX1005: a required attribute has no value.</summary>
    public static DiagnosticDescriptor MissingRequiredAttribute { get; } = new(
        "ISOX1005",
        "Missing required attribute",
        "Required attribute {0}.{1} has no value",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>ISOX1006: an element, attribute or value does not exist in the target version.</summary>
    public static DiagnosticDescriptor NotDefinedInVersion { get; } = new(
        "ISOX1006",
        "Not defined in this version",
        "{0} is not defined in ISOXML version {1} (introduced in version {2})",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>ISOX2001: a reference points to an ID that does not exist. The ID is kept.</summary>
    public static DiagnosticDescriptor UnresolvedReference { get; } = new(
        "ISOX2001",
        "Unresolved reference",
        "{0}.{1} references '{2}', which does not exist",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>ISOX2002: two elements have the same ID.</summary>
    public static DiagnosticDescriptor DuplicateId { get; } = new(
        "ISOX2002",
        "Duplicate ID",
        "The ID '{0}' is used more than once; references resolve to the first element",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>ISOX2003: a reference points to an element of the wrong type.</summary>
    public static DiagnosticDescriptor ReferenceTypeMismatch { get; } = new(
        "ISOX2003",
        "Reference to wrong element type",
        "{0}.{1} references '{2}', which is a {3}, not a {4}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>ISOX2004: a reference points to an element that has no ID yet.</summary>
    public static DiagnosticDescriptor ReferenceTargetWithoutId { get; } = new(
        "ISOX2004",
        "Referenced element has no ID",
        "{0}.{1} references an element that has no ID",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>ISOX2005: two IDs are spelled differently but have the same number, e.g. <c>CTR1</c> and <c>CTR01</c>.</summary>
    public static DiagnosticDescriptor IdsDifferOnlyInSpelling { get; } = new(
        "ISOX2005",
        "IDs differ only in spelling",
        "The IDs '{0}' and '{1}' have the same number; references that match only numerically resolve to '{1}'",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2006: a reference matches an ID only numerically, e.g. <c>CTR01</c> referencing <c>CTR1</c>.
    /// It is resolved, but software that compares IDs as text would treat it as broken.
    /// </summary>
    public static DiagnosticDescriptor ReferenceMatchedNumerically { get; } = new(
        "ISOX2006",
        "Reference matches only numerically",
        "{0}.{1} references '{2}', which matches '{3}' only numerically",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Reference);
}
