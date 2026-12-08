#if NET
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// Keeps <c>docs/diagnostics.md</c> in step with <see cref="IsoXmlDiagnostics"/>: the page is generated from the
/// descriptors and their documentation comments. When it is out of date, the test writes the new page and fails, so
/// the change shows up in the working tree.
/// </summary>
public sealed partial class DiagnosticCatalogTests
{
    private static readonly (string Prefix, string Heading)[] Groups =
    [
        ("ISOX1", "Structure (ISOX1xxx)"),
        ("ISOX2", "References (ISOX2xxx)"),
        ("ISOX3", "Semantics (ISOX3xxx)"),
        ("ISOX5", "Files (ISOX5xxx)"),
        ("ISOX6", "DDI data dictionary (ISOX6xxx)"),
        ("ISOX7", "Conversion (ISOX7xxx)"),
    ];

    [Fact]
    public void The_diagnostic_catalog_is_up_to_date()
    {
        var root = RepositoryRoot();
        Assert.SkipWhen(root is null, "Not run from the repository");

        var path = Path.Combine(root, "docs", "diagnostics.md");
        var expected = Catalog();
        var actual = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal) : null;
        if (actual != expected)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, expected, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Assert.Fail("docs/diagnostics.md was out of date and has been written again; review and commit it.");
        }
    }

    [Fact]
    public void Every_descriptor_is_in_a_group_and_documented()
    {
        var docs = Documentation();
        foreach (var (property, descriptor) in Descriptors())
        {
            Assert.Contains(Groups, g => descriptor.Id.StartsWith(g.Prefix, StringComparison.Ordinal));
            Assert.True(docs.ContainsKey(property.Name), descriptor.Id);
        }
    }

    private static string Catalog()
    {
        var docs = Documentation();
        var text = new StringBuilder();
        // The heading is appended on its own: a line starting with '#' would be a directive where NET is not defined.
        text.Append("# Diagnostics\n\n").Append(
            """
            <!-- Generated from IsoXmlDiagnostics by DiagnosticCatalogTests; do not edit by hand. -->

            Every problem the library finds in task data is reported as a `Diagnostic` with one of these codes, in the
            `Diagnostics` of the result of loading, saving, validating or converting. The `Strict` option of each
            operation throws an `IsoXmlDiagnosticsException` instead when there are errors. Codes are stable, so an
            application can filter or re-rank diagnostics by code. A diagnostic's `Arguments` hold the values its
            message is formatted from, in the order listed, so that an application can word it in its own language.

            """);

        foreach (var (prefix, heading) in Groups)
        {
            text.Append('\n').Append("## ").Append(heading).Append("\n\n");
            text.Append("| Code | Title | Severity |\n|---|---|---|\n");
            var group = Descriptors().Where(d => d.Descriptor.Id.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            foreach (var (_, d) in group)
            {
                text.Append(CultureInfo.InvariantCulture, $"| [{d.Id}](#{d.Id.ToLowerInvariant()}) | {d.Title} | {d.DefaultSeverity} |\n");
            }

            foreach (var (property, d) in group)
            {
                var (summary, remarks) = docs[property.Name];
                text.Append("\n### ").Append(d.Id).Append("\n\n");
                text.Append(CultureInfo.InvariantCulture, $"**{d.Title}**: {d.DefaultSeverity}, category {d.Category}, `IsoXmlDiagnostics.{property.Name}`\n\n");
                var description = Regex.Replace(summary, "^" + d.Id + ": ", string.Empty);
                text.Append(char.ToUpperInvariant(description[0])).Append(description[1..]).Append("\n\n");
                if (d.IsLoadOnly)
                {
                    text.Append("Only loading reports it; validation cannot repeat it (`IsLoadOnly`).\n\n");
                }

                text.Append("Message: `").Append(d.MessageFormat).Append("`\n");
                var arguments = Regex.Replace(remarks, "^Arguments: ", string.Empty).TrimEnd('.');
                if (arguments.Length > 0)
                {
                    text.Append("\nArguments:\n\n");
                    foreach (var argument in ArgumentSplit().Split(arguments))
                    {
                        text.Append("- ").Append(ArgumentStart().Replace(argument, "`$1`")).Append('\n');
                    }
                }
            }
        }

        // The raw string literal has the line endings of this file's working copy.
        return text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static (PropertyInfo Property, DiagnosticDescriptor Descriptor)[] Descriptors() =>
        [.. typeof(IsoXmlDiagnostics).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(DiagnosticDescriptor))
            .Select(p => (p, (DiagnosticDescriptor)p.GetValue(null)!))
            .OrderBy(p => p.Item2.Id, StringComparer.Ordinal)];

    // Summary and remarks of each descriptor property, as Markdown, from the library's documentation file.
    private static System.Collections.Generic.Dictionary<string, (string Summary, string Remarks)> Documentation()
    {
        var file = Path.ChangeExtension(typeof(IsoXmlDiagnostics).Assembly.Location, ".xml");
        const string Prefix = "P:AgriSharp.IsoXml.Diagnostics.IsoXmlDiagnostics.";
        return XDocument.Load(file).Descendants("member")
            .Where(m => ((string?)m.Attribute("name"))?.StartsWith(Prefix, StringComparison.Ordinal) == true)
            .ToDictionary(
                m => ((string)m.Attribute("name")!)[Prefix.Length..],
                m => (Markdown(m.Element("summary")), Markdown(m.Element("remarks"))));
    }

    private static string Markdown(XElement? element)
    {
        if (element is null)
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        foreach (var node in element.Nodes())
        {
            text.Append(node switch
            {
                XText t => t.Value,
                XElement { Name.LocalName: "c" } c => "`" + c.Value + "`",
                XElement { Name.LocalName: "see" } see when see.Attribute("langword") is { } word => "`" + word.Value + "`",
                XElement { Name.LocalName: "see" } see => "`" + CrefName((string)see.Attribute("cref")!) + "`",
                XElement e => Markdown(e),
                _ => string.Empty,
            });
        }

        return Whitespace().Replace(text.ToString(), " ").Trim();
    }

    // "M:AgriSharp.IsoXml.TaskDataSet.ValidateAsync(...)" becomes "TaskDataSet.ValidateAsync"; a type keeps its own name.
    private static string CrefName(string cref)
    {
        var kind = cref[0];
        var name = cref[2..].Split('(')[0];
        var parts = name.Split('.');
        return kind == 'T' ? parts[^1] : parts[^2] + "." + parts[^1];
    }

    private static string? RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "AgriSharp.IsoXml.slnx")))
            {
                return folder.FullName;
            }
        }

        return null;
    }

    // An argument starts at its placeholder: "{0} the value, {1} the attribute" splits before "{1}".
    [GeneratedRegex(@", (?=\{\d+\})")]
    private static partial Regex ArgumentSplit();

    // The placeholders an argument starts with, such as "{2}" or "{2} and {3}", set as code.
    [GeneratedRegex(@"^(\{\d+\}(?: (?:and|to) \{\d+\})?)")]
    private static partial Regex ArgumentStart();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
#endif
