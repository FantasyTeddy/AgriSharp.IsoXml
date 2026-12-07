using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.DataDictionary;

/// <summary>Parses the text export of the ISO 11783-11 data dictionary from isobus.net.</summary>
internal static class IsobusNetExportParser
{
    private const string EntityKey = "DD Entity:";

    // The fields of a block, in the order the export writes them. A field starts only where the next one is expected,
    // so text that happens to contain a field name (e.g. "Unit:" inside a definition) stays text.
    private static readonly string[] Keys =
    [
        "Definition:", "Comment:", "Typically used by Device Classes:", "Unit:", "Resolution:", "SAE SPN:",
        "CANBus Range:", "Display Range:", "Submit by:", "Submit Date:", "Submit Company:", "Revision Number:",
        "Current Status:", "Status Date:", "Status Comments:", "Attachments:",
    ];

    private const int Definition = 0;
    private const int Comment = 1;
    private const int DeviceClasses = 2;
    private const int Unit = 3;
    private const int Resolution = 4;
    private const int CanBusRange = 6;
    private const int Status = 12;

    private static readonly Regex EntityLine = new(@"^DD Entity:\s*(\d+)\s+(.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex RangeName = new(@"^(\d+)\s+", RegexOptions.CultureInvariant);
    private static readonly Regex DeviceClassLine = new(@"^(\d+)\s+-\s+(.*)$", RegexOptions.CultureInvariant);

    public static (List<DdiEntry> Entries, string? Version, IReadOnlyList<Diagnostic> Diagnostics) Parse(IReadOnlyList<string> lines)
    {
        var diagnostics = new List<Diagnostic>();
        var entries = new List<DdiEntry>();
        var seen = new HashSet<IsoDdi>();
        string? version = null;
        var start = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith(EntityKey, StringComparison.Ordinal))
            {
                start = i;
                break;
            }

            if (lines[i].StartsWith("Version:", StringComparison.Ordinal) && version is null)
            {
                version = Trimmed(lines[i].Substring("Version:".Length));
            }
        }

        if (start < 0)
        {
            throw new IsoXmlFormatException("The stream is not a DDI export of isobus.net: it holds no 'DD Entity' block.");
        }

        while (start < lines.Count)
        {
            var end = start + 1;
            while (end < lines.Count && !lines[end].StartsWith(EntityKey, StringComparison.Ordinal))
            {
                end++;
            }

            if (ParseHeader(lines[start], start, diagnostics) is var (number, name))
            {
                if (!seen.Add(new IsoDdi(number)))
                {
                    diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DdiExportDuplicateEntry, Line(start), number));
                }
                else
                {
                    entries.Add(ParseBlock(lines, start, end, number, name, diagnostics));
                }
            }

            start = end;
        }

        return (entries, version, diagnostics);
    }

    // The DDI number and name of a block; null if the block is skipped.
    private static (ushort Number, string Name)? ParseHeader(string header, int start, List<Diagnostic> diagnostics)
    {
        var match = EntityLine.Match(header);
        if (!match.Success || !ushort.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DdiExportEntryUnreadable, Line(start), header.Trim()));
            return null;
        }

        var name = match.Groups[2].Value.Trim();
        // "DD Entity: 57344 65534 Proprietary DDI Range": the proprietary range, not one DDI.
        if (number == 0xE000
            && RangeName.Match(name) is { Success: true } range
            && string.Equals(range.Groups[1].Value, "65534", StringComparison.Ordinal))
        {
            return null;
        }

        return (number, name);
    }

    private static DdiEntry ParseBlock(IReadOnlyList<string> lines, int start, int end, ushort number, string name, List<Diagnostic> diagnostics)
    {
        var fields = ReadFields(lines, start + 1, end, out var reached);
        if (reached < Keys.Length - 1)
        {
            // A field name is missing or changed: the text of the last field found runs on into the following fields,
            // so it is dropped with them.
            var first = Math.Max(reached, 0);
            for (var i = first; i < fields.Length; i++)
            {
                fields[i] = null;
            }

            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.DdiExportFieldMissing, Line(start), number, Keys[reached + 1].TrimEnd(':'), Keys[first].TrimEnd(':')));
        }

        var (unitSymbol, unitName) = SplitUnit(fields[Unit]);
        return new DdiEntry(new IsoDdi(number), name)
        {
            Definition = fields[Definition],
            Comment = fields[Comment],
            DeviceClasses = ParseDeviceClasses(fields[DeviceClasses], number, start, diagnostics),
            UnitSymbol = unitSymbol,
            UnitName = unitName,
            Resolution = ParseResolution(fields[Resolution], number, start, diagnostics),
            RawMinimum = ParseRange(fields[CanBusRange], number, start, diagnostics, out var maximum),
            RawMaximum = maximum,
            Status = fields[Status],
        };
    }

    private static string?[] ReadFields(IReadOnlyList<string> lines, int start, int end, out int reached)
    {
        var values = new string?[Keys.Length];
        var current = -1;
        var text = new StringBuilder();
        for (var i = start; i < end; i++)
        {
            var line = lines[i];
            var next = current + 1;
            if (next < Keys.Length && line.StartsWith(Keys[next], StringComparison.Ordinal))
            {
                Store();
                current = next;
                text.Clear().Append(line, Keys[next].Length, line.Length - Keys[next].Length);
            }
            else if (current >= 0)
            {
                text.Append('\n').Append(line);
            }
        }

        Store();
        reached = current;
        return values;

        void Store()
        {
            if (current >= 0)
            {
                values[current] = Trimmed(text.ToString());
            }
        }
    }

    private static (string? Symbol, string? Name) SplitUnit(string? unit)
    {
        if (unit is null)
        {
            return (null, null);
        }

        var separator = unit.IndexOf(" -", StringComparison.Ordinal);
        return separator < 0 ? (unit, null) : (Trimmed(unit.Substring(0, separator)), Trimmed(unit.Substring(separator + 2)));
    }

    private static System.Collections.ObjectModel.ReadOnlyCollection<DdiDeviceClass> ParseDeviceClasses(string? text, ushort number, int line, List<Diagnostic> diagnostics)
    {
        var classes = new List<DdiDeviceClass>();
        if (text is null)
        {
            return classes.AsReadOnly();
        }

        foreach (var raw in text.Split('\n'))
        {
            var item = raw.Trim();
            if (item.Length == 0 || string.Equals(item, "Not Assigned", StringComparison.Ordinal))
            {
                continue;
            }

            var match = DeviceClassLine.Match(item);
            if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var deviceClass))
            {
                classes.Add(new DdiDeviceClass(deviceClass, match.Groups[2].Value.Trim()));
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DdiExportFieldUnreadable, Line(line), number, "Typically used by Device Classes", item));
            }
        }

        return classes.AsReadOnly();
    }

    private static double? ParseResolution(string? text, ushort number, int line, List<Diagnostic> diagnostics)
    {
        if (text is null)
        {
            return null;
        }

        if (double.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var value)
            && !double.IsInfinity(value) && !double.IsNaN(value))
        {
            return value;
        }

        diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DdiExportFieldUnreadable, Line(line), number, "Resolution", text));
        return null;
    }

    private static long? ParseRange(string? text, ushort number, int line, List<Diagnostic> diagnostics, out long? maximum)
    {
        maximum = null;
        if (text is null || text == "-")
        {
            return null;
        }

        // "min - max", where min may be negative: split at the separator, not at a sign.
        var separator = text.IndexOf(" - ", StringComparison.Ordinal);
        if (separator > 0
            && ParseInteger(text.Substring(0, separator)) is { } min
            && ParseInteger(text.Substring(separator + 3)) is { } max
            && min <= max)
        {
            maximum = max;
            return min;
        }

        diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DdiExportFieldUnreadable, Line(line), number, "CANBus Range", text));
        return null;
    }

    // Decimal, or hexadecimal with 0x as in "0x00000000 - 0xFFFFFFFF" (unsigned, up to the largest long).
    private static long? ParseInteger(string text)
    {
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            var digits = text.Substring(2);
            return ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) && hex <= long.MaxValue
                ? (long)hex
                : null;
        }

        return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string? Trimmed(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static DiagnosticLocation Line(int index) => new(Line: index + 1);
}
