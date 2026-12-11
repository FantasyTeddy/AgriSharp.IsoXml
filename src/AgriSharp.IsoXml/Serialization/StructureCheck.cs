using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>Receives the problems the structural checks of an element find.</summary>
internal interface IStructureReporter
{
    /// <summary>The version whose rules apply.</summary>
    IsoVersion Version { get; }

    /// <summary>
    /// Whether the element is being written: then undefined enumeration values are reported (reading reports them where
    /// it parses them).
    /// </summary>
    bool IsWriting { get; }

    /// <summary>
    /// Whether an attribute is written as its typed value (a decimal rounded to its fraction digits), so that it is
    /// checked and named that way: not when it is read, nor when it is written as it was read.
    /// </summary>
    bool WritesTypedValue(IsoElement element, string attribute);

    void Report(IsoElement element, DiagnosticDescriptor descriptor, params object?[] args);
}

/// <summary>
/// The structural checks of values and child counts against the schema's restrictions. Called by generated code when a
/// file is read and when it is written.
/// </summary>
internal static class StructureCheck
{
    /// <summary>The range check of a number, in the unit of the file, which <paramref name="unit"/> names if it is not plain.</summary>
    public static void Range(IStructureReporter report, IsoElement e, string attribute, double value, double min, double max, string? unit = null)
    {
        if (value < min || value > max)
        {
            report.Report(
                e, IsoXmlDiagnostics.ValueOutOfRange, e.AttributeName(attribute), Text(value), Text(min), Text(max), unit is null ? string.Empty : " (" + unit + ")");
        }
    }

    /// <summary>The range check of a decimal, which is checked as it is written: rounded to its fraction digits, if it is.</summary>
    public static void Range(IStructureReporter report, IsoElement e, string attribute, double value, double min, double max, int fractionDigits)
    {
        if ((value < min || value > max) && report.WritesTypedValue(e, attribute))
        {
            value = double.Parse(ValueFormat.Format(value, fractionDigits), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        Range(report, e, attribute, value, min, max);
    }

    public static void Length(IStructureReporter report, IsoElement e, string attribute, string? value, int maxLength)
    {
        if (value is not null && CodePoints(value) is var length && length > maxLength)
        {
            report.Report(e, IsoXmlDiagnostics.TextTooLong, e.AttributeName(attribute), length, maxLength);
        }
    }

    public static void Pattern(IStructureReporter report, IsoElement e, string attribute, string? value, Regex regex, string pattern, bool collapseWhiteSpace)
    {
        if (value is not null && !regex.IsMatch(collapseWhiteSpace ? Collapse(value) : value))
        {
            report.Report(e, IsoXmlDiagnostics.PatternMismatch, e.AttributeName(attribute), value, pattern);
        }
    }

    public static void Children(IStructureReporter report, IsoElement e, string childCode, int count, int min, int max)
    {
        if (count < min)
        {
            report.Report(e, IsoXmlDiagnostics.ChildCount, e.ElementCode, count, childCode, ChildCountLimit.AtLeast, (int)report.Version, min);
        }
        else if (max >= 0 && count > max)
        {
            report.Report(e, IsoXmlDiagnostics.ChildCount, e.ElementCode, count, childCode, ChildCountLimit.AtMost, (int)report.Version, max);
        }
    }

    /// <summary>
    /// A whole-value regular expression for a schema pattern: XSD patterns are implicitly anchored (<c>$</c> would also
    /// match before a final line feed), and their <c>.</c> matches no carriage return or line feed.
    /// </summary>
    public static Regex Compile(string pattern)
    {
        var translated = new StringBuilder(pattern.Length + 16);
        var inClass = false;
        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            if (ch == '\\' && i + 1 < pattern.Length)
            {
                _ = translated.Append(ch).Append(pattern[++i]);
                continue;
            }

            inClass = ch == '[' || (inClass && ch != ']');
            _ = ch == '.' && !inClass ? translated.Append(@"[^\n\r]") : translated.Append(ch);
        }

        return new Regex(@"\A(?:" + translated + @")\z", RegexOptions.CultureInvariant);
    }

    /// <summary>The days of a GPS date since 1980-01-01.</summary>
    public static double GpsDays(DateTime value) => (value - ValueFormat.GpsEpoch).Days;

    // XSD's whiteSpace collapse: white space is the space, tab, line feed and carriage return.
    private static string Collapse(string value) =>
        string.Join(" ", value.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries));

    // XSD counts characters, not UTF-16 code units.
    private static int CodePoints(string value)
    {
        var count = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }

            count++;
        }

        return count;
    }

    // As an xs:decimal: without exponent, e.g. 0.000000001.
    private static string Text(double value) => ValueFormat.Format(value, IsoAttrAttribute.AnyFractionDigits);
}
