using System;
using System.Globalization;
using System.Text;
using System.Xml;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>Parses attribute values. Called by generated code.</summary>
internal static class ValueReader
{
    private const NumberStyles IntegerStyle = NumberStyles.AllowLeadingSign;

    public static byte? ReadByte(IsoElement e, string attribute, string text, ReadContext context)
    {
        if (byte.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var value))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value));
            return value;
        }

        context.ReportInvalid(e, attribute, text, "unsignedByte");
        return null;
    }

    public static ushort? ReadUInt16(IsoElement e, string attribute, string text, ReadContext context)
    {
        if (ushort.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var value))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value));
            return value;
        }

        context.ReportInvalid(e, attribute, text, "unsignedShort");
        return null;
    }

    public static int? ReadInt32(IsoElement e, string attribute, string text, ReadContext context)
    {
        if (int.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var value))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value));
            return value;
        }

        context.ReportInvalid(e, attribute, text, "integer");
        return null;
    }

    public static uint? ReadUInt32(IsoElement e, string attribute, string text, ReadContext context)
    {
        if (uint.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var value))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value));
            return value;
        }

        context.ReportInvalid(e, attribute, text, "unsigned integer");
        return null;
    }

    public static long? ReadInt64(IsoElement e, string attribute, string text, ReadContext context)
    {
        if (long.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var value))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value));
            return value;
        }

        context.ReportInvalid(e, attribute, text, "long");
        return null;
    }

    public static IsoDdi? ReadDdi(IsoElement e, string attribute, string text, ReadContext context) =>
        IsoDdi.TryParse(text, out var value) ? Parsed(e, attribute, text, value, value.ToString()) : Invalid<IsoDdi>(e, attribute, text, context, "hexBinary (2 bytes)");

    public static IsoName? ReadName(IsoElement e, string attribute, string text, ReadContext context) =>
        IsoName.TryParse(text, out var value) ? Parsed(e, attribute, text, value, value.ToString()) : Invalid<IsoName>(e, attribute, text, context, "hexBinary (8 bytes)");

    public static IsoStructureLabel? ReadStructureLabel(IsoElement e, string attribute, string text, ReadContext context) =>
        IsoStructureLabel.TryParse(text, out var value) ? Parsed(e, attribute, text, value, value.ToString()) : Invalid<IsoStructureLabel>(e, attribute, text, context, "structure label");

    public static IsoLocalizationLabel? ReadLocalizationLabel(IsoElement e, string attribute, string text, ReadContext context) =>
        IsoLocalizationLabel.TryParse(text, out var value) ? Parsed(e, attribute, text, value, value.ToString()) : Invalid<IsoLocalizationLabel>(e, attribute, text, context, "localization label");

    public static IsoDateTime? ReadDateTime(IsoElement e, string attribute, string text, ReadContext context) =>
        IsoDateTime.TryParse(text, out var value) ? Parsed(e, attribute, text, value, value.ToString()) : Invalid<IsoDateTime>(e, attribute, text, context, "dateTime");

    /// <summary>Reads a whole number of units (<paramref name="ticksPerUnit"/>) as a duration.</summary>
    public static TimeSpan? ReadDuration(IsoElement e, string attribute, string text, long ticksPerUnit, bool signed, ReadContext context)
    {
        if (long.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var units)
            && (signed || units >= 0)
            && units <= long.MaxValue / ticksPerUnit
            && units >= long.MinValue / ticksPerUnit)
        {
            var value = TimeSpan.FromTicks(units * ticksPerUnit);
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value, ticksPerUnit));
            return value;
        }

        // Also for an xs:(unsigned)long beyond what a TimeSpan holds: the message names the range read.
        var max = (long.MaxValue / ticksPerUnit).ToString(CultureInfo.InvariantCulture);
        var unit = ticksPerUnit == TimeSpan.TicksPerSecond ? "seconds" : "milliseconds";
        context.ReportInvalid(e, attribute, text, $"duration in whole {unit}, {(signed ? "-" + max : "0")} to {max}");
        return null;
    }

    /// <summary>Reads a GPS date: the days since 1980-01-01, as a <see cref="DateTime"/> in UTC.</summary>
    public static DateTime? ReadGpsDate(IsoElement e, string attribute, string text, ReadContext context)
    {
        if (ushort.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var days))
        {
            var value = ValueFormat.GpsEpoch.AddDays(days);
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.FormatGpsDate(value));
            return value;
        }

        context.ReportInvalid(e, attribute, text, "unsignedShort");
        return null;
    }

    private static T? Parsed<T>(IsoElement e, string attribute, string text, T value, string canonical)
        where T : struct
    {
        ReadContext.KeepRawIfDifferent(e, attribute, text, canonical);
        return value;
    }

    private static T? Invalid<T>(IsoElement e, string attribute, string text, ReadContext context, string typeName)
        where T : struct
    {
        context.ReportInvalid(e, attribute, text, typeName);
        return null;
    }

    /// <summary>
    /// Reads a number. <paramref name="fractionDigits"/> is the XSD's <c>fractionDigits</c> of an <c>xs:decimal</c>, or
    /// -1 for an <c>xs:double</c>; it decides the canonical spelling, so that other spellings are kept as written.
    /// </summary>
    public static double? ReadDouble(IsoElement e, string attribute, string text, int fractionDigits, ReadContext context)
    {
        // xs:decimal has no exponent; neither allows surrounding whitespace, as for the integer types.
        var style = fractionDigits == ValueFormat.Shortest
            ? NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent
            : NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (double.TryParse(text, style, CultureInfo.InvariantCulture, out var value) && ValueFormat.IsFinite(value))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value, fractionDigits));
            return value;
        }

        context.ReportInvalid(e, attribute, text, fractionDigits == ValueFormat.Shortest ? "double" : "decimal");
        return null;
    }

    /// <summary>Reads the element's own ID; the type code must match the element.</summary>
    public static IsoId? ReadId(IsoElement e, string attribute, string text, string expectedCode, ReadContext context)
    {
        if (IsoId.TryParse(text, out var id) && string.Equals(id.TypeCode, expectedCode, System.StringComparison.Ordinal))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, id.ToString());
            return id;
        }

        context.ReportInvalid(e, attribute, text, expectedCode + " ID");
        return null;
    }

    /// <summary>Reads a reference as unresolved; it is resolved once the whole document is read.</summary>
    public static Ref<T>? ReadRef<T>(IsoElement e, string attribute, string text, ReadContext context)
        where T : IsoElement
    {
        if (IsoId.TryParse(text, out var id) && (typeof(T) != typeof(IsoElement) || LinkTargets.IsLinkable(id.TypeCode)))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, id.ToString());
            return Ref.Unresolved<T>(id);
        }

        context.ReportInvalid(e, attribute, text, "ID reference");
        return null;
    }
}

/// <summary>Formats values in their canonical form. Called by generated code.</summary>
internal static class ValueFormat
{
    public static string Format(byte value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(ushort value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(uint value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Format(IsoDdi value) => value.ToString();

    public static string Format(IsoName value) => value.ToString();

    public static string Format(IsoDateTime value) => value.ToString();

    /// <summary>The first day of a GPS date: 1980-01-01, in UTC.</summary>
    public static readonly DateTime GpsEpoch = new(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>A duration as the whole number of units of <paramref name="ticksPerUnit"/> ticks it holds.</summary>
    public static string Format(TimeSpan value, long ticksPerUnit) => (value.Ticks / ticksPerUnit).ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether a duration is a whole number of units, and not negative unless the XSD type is signed.</summary>
    public static bool IsDuration(TimeSpan value, long ticksPerUnit, bool signed) =>
        value.Ticks % ticksPerUnit == 0 && (signed || value >= TimeSpan.Zero);

    /// <summary>A GPS date as the days since 1980-01-01.</summary>
    public static string FormatGpsDate(DateTime value) => (value - GpsEpoch).Days.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether a date can be a GPS date: UTC, midnight, from 1980-01-01 to 65535 days later.</summary>
    public static bool IsGpsDate(DateTime value) =>
        value.Kind == DateTimeKind.Utc && value.TimeOfDay == TimeSpan.Zero && value >= GpsEpoch && (value - GpsEpoch).Days <= ushort.MaxValue;

    // The default label has no bytes and is not a label: it is written as missing.
    public static string? Format(IsoStructureLabel value) => value.Length == 0 ? null : value.ToString();

    public static string? Format(IsoLocalizationLabel value) => value.Length == 0 ? null : value.ToString();

    /// <summary>The <c>fractionDigits</c> value that stands for an <c>xs:double</c>: the shortest text that reads back.</summary>
    public const int Shortest = -1;

    /// <summary>Whether a number can be written: <c>NaN</c> and infinities are not used in task data.</summary>
    public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>
    /// Whether XML 1.0 can hold the text: no control characters other than tab, line feed and carriage return, no
    /// U+FFFE or U+FFFF, and no unpaired surrogate.
    /// </summary>
    public static bool IsXmlText(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (!System.Xml.XmlConvert.IsXmlChar(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Formats a finite number without exponent, as many task data readers do not accept one: rounded to at most
    /// <paramref name="fractionDigits"/> for an <c>xs:decimal</c>, or for an <c>xs:double</c>
    /// (<see cref="Shortest"/>) the shortest text that reads back as the same value. A decimal keeps 15 significant
    /// digits (see <see cref="DecimalOf.Double"/>).
    /// </summary>
    public static string Format(double value, int fractionDigits)
    {
        string text;
        if (fractionDigits == Shortest)
        {
            text = ExpandExponent(ShortestRoundTrip(value));
        }
        else if (Math.Abs(value) < 7.9e27)
        {
            var rounded = Math.Round(DecimalOf.Double(value), Math.Min(fractionDigits, 28), MidpointRounding.AwayFromZero);
            text = rounded.ToString("F" + Math.Min(fractionDigits, 28).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            if (fractionDigits > 0)
            {
                text = text.TrimEnd('0').TrimEnd('.');
            }
        }
        else
        {
            // Beyond decimal's range a value has no fraction digits a double could hold.
            text = ExpandExponent(ShortestRoundTrip(value));
        }

        return text == "-0" ? "0" : text;
    }

    private static string ShortestRoundTrip(double value)
    {
#if NETCOREAPP3_0_OR_GREATER
        return value.ToString("R", CultureInfo.InvariantCulture);
#else
        // On .NET Core 3.0 and later, "R" gives the shortest text that reads back. .NET Framework's "R" does not always
        // read back, and its parsing is one unit in the last place off for some texts, so the text is checked exactly
        // rather than parsed back: the first of 15, 16 and 17 digits that reads back as the value; 17 digits always do.
        // The text may differ from .NET Core's in its last digits; it reads back as the same value.
        if (ParsesExactly)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        foreach (var format in ShorterFormats)
        {
            var text = value.ToString(format, CultureInfo.InvariantCulture);
            if (ExactDouble.IsNearest(text, value))
            {
                return text;
            }
        }

        return value.ToString("G17", CultureInfo.InvariantCulture);
#endif
    }

#if !NETCOREAPP3_0_OR_GREATER
    private static readonly string[] ShorterFormats = ["G15", "G16"];

    // Whether this runtime formats "R" and parses doubles exactly: .NET Core 3.0 and later, which may run this build.
    private static readonly bool ParsesExactly =
        Environment.Version.Major >= 5
        || System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription.StartsWith(
            ".NET Core 3.", StringComparison.Ordinal);
#endif

    /// <summary>Rewrites a number such as <c>-1.5E-05</c> as <c>-0.000015</c>.</summary>
    private static string ExpandExponent(string text)
    {
        var e = text.IndexOfAny(['E', 'e']);
        if (e < 0)
        {
            return text;
        }

        // The digits of the mantissa, and where the decimal point sits among them.
        var negative = text[0] == '-';
        var digits = new StringBuilder();
        var point = -1;
        for (var i = negative ? 1 : 0; i < e; i++)
        {
            if (text[i] == '.')
            {
                point = digits.Length;
            }
            else
            {
                _ = digits.Append(text[i]);
            }
        }

        if (point < 0)
        {
            point = digits.Length;
        }

        var exponentSign = text[e + 1] == '-' ? -1 : 1;
        var exponent = 0;
        for (var i = text[e + 1] is '-' or '+' ? e + 2 : e + 1; i < text.Length; i++)
        {
            exponent = (exponent * 10) + (text[i] - '0');
        }

        point += exponentSign * exponent;
        var result = new StringBuilder(negative ? "-" : string.Empty);
        if (point <= 0)
        {
            _ = result.Append("0.").Append('0', -point).Append(digits);
        }
        else if (point >= digits.Length)
        {
            _ = result.Append(digits).Append('0', point - digits.Length);
        }
        else
        {
            _ = result.Append(digits.ToString(0, point)).Append('.').Append(digits.ToString(point, digits.Length - point));
        }

        return result.ToString();
    }
}

/// <summary>Writes attribute values. Called by generated code.</summary>
internal static class ValueWriter
{
    /// <summary>
    /// Writes an attribute. <paramref name="formatted"/> is the canonical text of the typed value, or
    /// <see langword="null"/> if the property has no value. Returns whether anything was written.
    /// </summary>
    public static bool Write(XmlWriter writer, IsoElement e, string attribute, string? formatted, bool required, WriteContext context)
    {
        // A raw value exists only while the property still holds the value that was read (see IsoElement).
        // With no typed value it is an invalid value that must not be lost; otherwise it is an alternative
        // spelling of the typed value, used in Preserve mode.
        var text = formatted is null ? e.GetRawValue(attribute) : KeptRaw(e, attribute, context.Preserve) ?? formatted;
        if (text is null)
        {
            if (required)
            {
                context.Report(e, IsoXmlDiagnostics.MissingRequiredAttribute, e.AttributeName(attribute));
            }

            return false;
        }

        if (formatted is null && e.InvalidValueType(attribute) is { } type)
        {
            context.Report(e, IsoXmlDiagnostics.InvalidAttributeValue, text, e.AttributeName(attribute), type);
        }

        writer.WriteAttributeString(attribute, text);
        return true;
    }

    public static bool WriteRef<T>(XmlWriter writer, IsoElement e, string attribute, Ref<T>? reference, bool required, WriteContext context)
        where T : IsoElement
    {
        if (reference is null)
        {
            return Write(writer, e, attribute, null, required, context);
        }

        string? text;
        if (reference.Target is { } target)
        {
            text = ReferenceText(e, attribute, target, context.Preserve);
            if (text is null)
            {
                context.Report(e, IsoXmlDiagnostics.ReferenceTargetWithoutId, e.AttributeName(attribute));
                return false;
            }
        }
        else
        {
            text = KeptRaw(e, attribute, context.Preserve) ?? reference.Id!.Value.ToString();
        }

        writer.WriteAttributeString(attribute, text);
        return true;
    }

    /// <summary>
    /// The text read from the file that is written instead of the typed value's canonical text: in Preserve mode, while
    /// the element keeps it (see IsoElement).
    /// </summary>
    public static string? KeptRaw(IsoElement e, string attribute, bool preserve) => preserve ? e.GetRawValue(attribute) : null;

    /// <summary>
    /// The text a resolved reference is written with, or <see langword="null"/> if its target has no ID. The spelling
    /// read from the file is kept while it still denotes the target's ID (this also keeps references that matched only
    /// numerically unchanged); otherwise the ID is spelled like the target's own ID attribute is written.
    /// </summary>
    public static string? ReferenceText(IsoElement owner, string attribute, IsoElement target, bool preserve)
    {
        var raw = KeptRaw(owner, attribute, preserve);
        return raw is not null && target.ReferenceId is { } targetId && IsoId.TryParse(raw, out var rawId) && rawId == targetId
            ? raw
            : target.FormatIdForReference(preserve);
    }
}
