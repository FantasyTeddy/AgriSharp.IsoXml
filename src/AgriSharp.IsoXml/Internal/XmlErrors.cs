using System.Globalization;
using System.Xml;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Internal;

/// <summary>
/// XML errors in the library's own words. The message of an <see cref="XmlException"/> is not used: trimmed apps may
/// replace .NET's texts with resource keys (UseSystemResourceKeys, the default in Blazor WebAssembly).
/// </summary>
internal static class XmlErrors
{
    /// <summary>
    /// "<paramref name="subject"/> is not well-formed XML at line 3, position 7." A refused document type declaration
    /// has no position, so an error without one may also be that.
    /// </summary>
    public static string Message(string subject, XmlException ex) =>
        ex.LineNumber <= 0 ? subject + " is not well-formed XML, or contains a document type declaration (DTD), which is not read for security reasons."
        : ex.LinePosition <= 0 ? $"{subject} is not well-formed XML at line {Number(ex.LineNumber)}."
        : $"{subject} is not well-formed XML at line {Number(ex.LineNumber)}, position {Number(ex.LinePosition)}.";

    /// <summary>Where the error is in <paramref name="filePath"/>; the line and position only if known.</summary>
    public static DiagnosticLocation Location(string? filePath, XmlException ex) =>
        new(filePath, ex.LineNumber > 0 ? ex.LineNumber : null, ex.LinePosition > 0 ? ex.LinePosition : null);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
