namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// Why something cannot be converted to another version: an argument of
/// <see cref="IsoXmlDiagnostics.CannotBeConverted"/>. The English message states it in the words given here, where
/// <c>{1}</c> is the target version and <c>{3}</c> onwards are the further arguments each value names.
/// </summary>
/// <remarks>
/// <para>
/// Its values are part of that diagnostic's contract, including the argument positions their words refer to;
/// a value keeps its number.
/// </para>
/// </remarks>
public enum ConversionRefusal
{
    /// <summary>"{3} has {4} bytes; version 3 allows exactly {5}": {3} the attribute, {4} its length, {5} the length version 3 allows.</summary>
    LabelLength = 0,

    /// <summary>
    /// "{3} is empty, which version {4} allows only for a value held in a binary point file": {3} the attribute, {4}
    /// the version that allows it.
    /// </summary>
    EmptyValue = 1,

    /// <summary>"it has {3} {4} elements; version {1} allows at least {5}": {3} the count, {4} the child code, {5} the minimum.</summary>
    ChildCountBelowMinimum = 2,

    /// <summary>"it has {3} {4} elements; version {1} allows exactly {5}": {3} the count, {4} the child code, {5} the count allowed.</summary>
    ChildCountNotExact = 3,

    /// <summary>"it has {3} {4} elements; version {1} allows {5} to {6}": {3} the count, {4} the child code, {5} and {6} the limits.</summary>
    ChildCountOutOfRange = 4,

    /// <summary>"it cannot be read, so its elements cannot be converted": an external file.</summary>
    ExternalFileUnreadable = 5,

    /// <summary>"{3}": its point file cannot be read; {3} the reason, which names the file, as the system or the reader gives it.</summary>
    PointFileUnreadable = 6,

    /// <summary>
    /// "its point file '{3}' holds points of type {4}, which version {1} does not define; replace it with points of a
    /// type it defines, or remove it": {3} the file, {4} the types, by name and value.
    /// </summary>
    PointTypesNotInTarget = 7,

    /// <summary>"it has no type, which version 3 requires": a point of a point file.</summary>
    PointWithoutType = 8,
}
