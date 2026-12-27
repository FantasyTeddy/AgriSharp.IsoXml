using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>Reads a TimeLog header.</summary>
internal static class TimeLogHeaderParser
{
    private static readonly XmlReaderSettings ReaderSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreWhitespace = true,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CloseInput = false,
    };

    /// <summary>Parses a header; throws <see cref="IsoXmlFormatException"/> if the layout of the records cannot be known.</summary>
    /// <param name="content">The header file's content.</param>
    /// <param name="fileName">The header file's path, which diagnostics and locations name.</param>
    /// <param name="subject">How an exception's message names the header, or <see langword="null"/> for "The TimeLog header '…'".</param>
    public static (TimeLogHeader Header, List<Diagnostic> Diagnostics) Parse(ArraySegment<byte> content, string fileName, string? subject = null)
    {
        subject ??= $"The TimeLog header '{fileName}'";
        XElement root;
        try
        {
            using var stream = new MemoryStream(content.Array!, content.Offset, content.Count, writable: false);
            using var reader = new NestingLimitReader(XmlReader.Create(stream, ReaderSettings), subject, fileName);
            root = XDocument.Load(reader, System.Xml.Linq.LoadOptions.SetLineInfo).Root!;
        }
        catch (XmlException ex)
        {
            throw new IsoXmlFormatException(XmlErrors.Message(subject, ex), XmlErrors.Location(fileName, ex), ex);
        }

        if (root.Name != "TIM")
        {
            throw new IsoXmlFormatException(
                $"{subject} has the root element '{root.Name}' instead of TIM (without a namespace).", Location(fileName, root, root.Name.LocalName));
        }

        var diagnostics = new List<Diagnostic>();
        if (root.Attribute("A") is { Value.Length: > 0 } start)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.TimeLogHeaderValueIgnored, Location(fileName, root, "TIM"), fileName, $"TIM.A '{start.Value}'", TimeLogHeaderIssue.TimeStated, null));
        }

        var positions = root.Elements("PTN").ToList();
        var (logged, fixedFields, fixedValues) = positions.Count > 0
            ? ParsePosition(positions[0], fileName, subject, diagnostics)
            : (TimeLogPositionFields.None, TimeLogPositionFields.None, default);
        for (var i = 1; i < positions.Count; i++)
        {
            var path = "TIM/PTN[" + i.ToString(CultureInfo.InvariantCulture) + "]";
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.TimeLogHeaderValueIgnored, Location(fileName, positions[i], path), fileName, path, TimeLogHeaderIssue.SecondPosition, null));
        }

        var values = new List<TimeLogValueDefinition>();
        foreach (var dlv in root.Elements("DLV"))
        {
            values.Add(ParseValue(dlv, values.Count, fileName, diagnostics));
        }

        if (values.Count > TimeLogFormat.MaxValues)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.TimeLogHeaderValueIgnored,
                Location(fileName, root.Elements("DLV").ElementAt(TimeLogFormat.MaxValues), "TIM/DLV[" + TimeLogFormat.MaxValues.ToString(CultureInfo.InvariantCulture) + "]"),
                fileName,
                "DLV " + TimeLogFormat.MaxValues.ToString(CultureInfo.InvariantCulture) + " and later",
                TimeLogHeaderIssue.BeyondMaximumValues,
                TimeLogFormat.MaxValues));
        }

        var header = new TimeLogHeader(logged, fixedFields, fixedValues, values)
        {
            StatesTimeAndPosition = HasValue(root, "A") && logged == TimeLogPositionFields.None && positions.Count > 0
                && HasValue(positions[0], "A") && HasValue(positions[0], "B") && HasValue(positions[0], "D"),
        };
        return (header, diagnostics);
    }

    private static bool HasValue(XElement element, string attribute) => element.Attribute(attribute) is { Value.Length: > 0 };

    private static (TimeLogPositionFields Logged, TimeLogPositionFields Fixed, FixedPositionValues Values) ParsePosition(
        XElement ptn, string fileName, string subject, List<Diagnostic> diagnostics)
    {
        var logged = TimeLogPositionFields.None;
        var fixedFields = TimeLogPositionFields.None;
        var values = default(FixedPositionValues);
        foreach (var attribute in ptn.Attributes().Where(a => a.Name.Namespace == XNamespace.None && !a.IsNamespaceDeclaration))
        {
            var name = attribute.Name.LocalName;
            var entry = Array.Find(TimeLogFormat.Layout, l => string.Equals(l.Attribute, name, StringComparison.Ordinal));
            if (entry.Attribute is null)
            {
                if (attribute.Value.Length == 0)
                {
                    throw new IsoXmlFormatException(
                        $"{subject} logs the position field PTN.{name}, whose size in a record is not known; its records cannot be read.",
                        Location(fileName, ptn, "TIM/PTN[0]"));
                }

                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.TimeLogHeaderValueIgnored,
                    Location(fileName, ptn, "TIM/PTN[0]"),
                    fileName,
                    $"PTN.{name} '{attribute.Value}'",
                    TimeLogHeaderIssue.UnknownPositionField,
                    null));
                continue;
            }

            if (attribute.Value.Length == 0)
            {
                logged |= entry.Field;
            }
            else if (TrySetFixed(ref values, entry.Field, attribute.Value))
            {
                fixedFields |= entry.Field;
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.TimeLogHeaderValueIgnored, Location(fileName, ptn, "TIM/PTN[0]"), fileName, $"PTN.{name} '{attribute.Value}'", TimeLogHeaderIssue.InvalidPositionValue, null));
            }
        }

        return (logged, fixedFields, values);
    }

    private static bool TrySetFixed(ref FixedPositionValues values, TimeLogPositionFields field, string text)
    {
        // Lexical rules as for the task data: a sign is allowed, white space is not.
        const NumberStyles Decimal = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        const NumberStyles Integer = NumberStyles.AllowLeadingSign;
        var culture = CultureInfo.InvariantCulture;
        switch (field)
        {
            case TimeLogPositionFields.North when double.TryParse(text, Decimal, culture, out var north) && TimeLogFormat.IsLatitude(north):
                values = values with { North = north };
                return true;
            case TimeLogPositionFields.East when double.TryParse(text, Decimal, culture, out var east) && TimeLogFormat.IsLongitude(east):
                values = values with { East = east };
                return true;
            case TimeLogPositionFields.Up when long.TryParse(text, Integer, culture, out var up):
                values = values with { Up = up };
                return true;
            case TimeLogPositionFields.Status when IsStatus(text, out var status):
                values = values with { Status = status };
                return true;
            case TimeLogPositionFields.Pdop when double.TryParse(text, Decimal, culture, out var pdop) && TimeLogFormat.IsDop(pdop):
                values = values with { Pdop = pdop };
                return true;
            case TimeLogPositionFields.Hdop when double.TryParse(text, Decimal, culture, out var hdop) && TimeLogFormat.IsDop(hdop):
                values = values with { Hdop = hdop };
                return true;
            case TimeLogPositionFields.Satellites when byte.TryParse(text, Integer, culture, out var satellites) && TimeLogFormat.IsSatellites(satellites):
                values = values with { Satellites = satellites };
                return true;
            case TimeLogPositionFields.GpsUtcTime when uint.TryParse(text, Integer, culture, out var time) && TimeLogFormat.IsGpsTime(time):
                values = values with { GpsUtcTime = time };
                return true;
            case TimeLogPositionFields.GpsUtcDate when ushort.TryParse(text, Integer, culture, out var date) && TimeLogFormat.IsGpsDate(date):
                values = values with { GpsUtcDate = date };
                return true;
            default:
                return false;
        }
    }

    private static TimeLogValueDefinition ParseValue(XElement dlv, int index, string fileName, List<Diagnostic> diagnostics)
    {
        var path = "TIM/DLV[" + index.ToString(CultureInfo.InvariantCulture) + "]";
        var location = Location(fileName, dlv, path);

        void Invalid(string attribute, string? text) => diagnostics.Add(Diagnostic.Create(
            IsoXmlDiagnostics.InvalidTimeLogValueDefinition, location, fileName, index, attribute, text ?? string.Empty));

        IsoDdi? ddi = null;
        var ddiText = (string?)dlv.Attribute("A");
        if (IsoDdi.TryParse(ddiText, out var parsedDdi))
        {
            ddi = parsedDdi;
        }
        else
        {
            Invalid("DDI (A)", ddiText);
        }

        if (dlv.Attribute("B") is { Value.Length: > 0 } fixedValue)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.TimeLogHeaderValueIgnored, location, fileName, $"DLV {index.ToString(CultureInfo.InvariantCulture)} B '{fixedValue.Value}'", TimeLogHeaderIssue.FixedValue, null));
        }

        IsoId? deviceElement = null;
        var deviceElementText = (string?)dlv.Attribute("C");
        if (IsoId.TryParse(deviceElementText, out var parsedId) && string.Equals(parsedId.TypeCode, "DET", StringComparison.Ordinal))
        {
            deviceElement = parsedId;
        }
        else
        {
            Invalid("device element ID (C)", deviceElementText);
        }

        // The ranges are the schema's.
        T? Optional<T>(string attribute, string description, TryParse<T> tryParse, T max)
            where T : struct, IComparable<T>
        {
            var text = (string?)dlv.Attribute(attribute);
            if (text is null)
            {
                return null;
            }

            if (tryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value.CompareTo(max) <= 0)
            {
                return value;
            }

            Invalid(description, text);
            return null;
        }

        var pgn = Optional<uint>("D", "PGN (D)", uint.TryParse, 262_143);
        var startBit = Optional<byte>("E", "PGN start bit (E)", byte.TryParse, 63);
        var stopBit = Optional<byte>("F", "PGN stop bit (F)", byte.TryParse, 63);
        return new TimeLogValueDefinition(index, ddi, deviceElement, pgn, startBit, stopBit);
    }

    // The schema's PTN.D is an enumeration of the texts "0" to "15".
    private static bool IsStatus(string text, out byte status)
    {
        status = 0;
        if (text is not { Length: 1 or 2 } || text[0] is < '0' or > '9' || (text.Length == 2 && (text[0] != '1' || text[1] is < '0' or > '5')))
        {
            return false;
        }

        status = byte.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        return true;
    }

    private static DiagnosticLocation Location(string fileName, XElement element, string path)
    {
        var line = (IXmlLineInfo)element;
        return line.HasLineInfo()
            ? new DiagnosticLocation(fileName, line.LineNumber, line.LinePosition, path)
            : new DiagnosticLocation(fileName, ElementPath: path);
    }

    private delegate bool TryParse<T>(string text, NumberStyles styles, IFormatProvider provider, out T value);
}
