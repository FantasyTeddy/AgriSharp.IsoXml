using System.Globalization;
using System.Xml;
using AgriSharp.IsoXml.Diagnostics;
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

    public static ulong? ReadUInt64(IsoElement e, string attribute, string text, ReadContext context)
    {
        if (ulong.TryParse(text, IntegerStyle, CultureInfo.InvariantCulture, out var value))
        {
            ReadContext.KeepRawIfDifferent(e, attribute, text, ValueFormat.Format(value));
            return value;
        }

        context.ReportInvalid(e, attribute, text, "unsignedLong");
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
        where T : IsoElement, IIsoIdentifiable
    {
        if (IsoId.TryParse(text, out var id))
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

    public static string Format(ulong value) => value.ToString(CultureInfo.InvariantCulture);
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
        var raw = e.GetRawValue(attribute);
        var text = formatted is null ? raw : (context.Preserve && raw is not null ? raw : formatted);
        if (text is null)
        {
            if (required)
            {
                context.Report(e, IsoXmlDiagnostics.MissingRequiredAttribute, e.ElementCode, attribute);
            }

            return false;
        }

        writer.WriteAttributeString(attribute, text);
        return true;
    }

    public static bool WriteRef<T>(XmlWriter writer, IsoElement e, string attribute, Ref<T>? reference, bool required, WriteContext context)
        where T : IsoElement, IIsoIdentifiable
    {
        if (reference is null)
        {
            return Write(writer, e, attribute, null, required, context);
        }

        string? text;
        if (reference.Target is { } target)
        {
            // Keep the spelling read from the file while it still denotes the target's ID (this also keeps
            // references that matched only numerically unchanged); otherwise spell the ID like the target's
            // own ID attribute is written.
            var raw = context.Preserve ? e.GetRawValue(attribute) : null;
            text = raw is not null && target.Id is { } targetId && IsoId.TryParse(raw, out var rawId) && rawId == targetId
                ? raw
                : target.FormatIdForReference(context.Preserve);
            if (text is null)
            {
                context.Report(e, IsoXmlDiagnostics.ReferenceTargetWithoutId, e.ElementCode, attribute);
                return false;
            }
        }
        else
        {
            var raw = context.Preserve ? e.GetRawValue(attribute) : null;
            text = raw ?? reference.Id!.Value.ToString();
        }

        writer.WriteAttributeString(attribute, text);
        return true;
    }
}
