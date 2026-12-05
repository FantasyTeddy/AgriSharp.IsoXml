using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>How values and child order are written.</summary>
internal enum XmlWriteMode
{
    /// <summary>The output equals the input except for whitespace and attribute order.</summary>
    Preserve,

    /// <summary>Canonical element order and standard formatting.</summary>
    Normalize,
}

/// <summary>Options for writing one XML file.</summary>
internal sealed record XmlWriteOptions(
    XmlWriteMode Mode = XmlWriteMode.Preserve,
    bool DropUnknownContent = false,
    IsoVersion? Version = null,
    string? FilePath = null);

/// <summary>State while writing one XML file.</summary>
internal sealed class WriteContext(IsoVersion version, XmlWriteOptions options)
{
    public IsoVersion Version { get; } = version;

    public XmlWriteOptions Options { get; } = options;

    public bool Preserve => Options.Mode == XmlWriteMode.Preserve;

    public List<Diagnostic> Diagnostics { get; } = [];

    public void Report(IsoElement element, DiagnosticDescriptor descriptor, params object?[] args)
    {
        Diagnostics.Add(Diagnostic.Create(descriptor, ElementLocation.For(element, Options.FilePath), args));
    }

    public void ReportNotInVersion(IsoElement element, string what, IsoVersion since)
    {
        Report(element, IsoXmlDiagnostics.NotDefinedInVersion, what, (int)Version, (int)since);
    }
}

/// <summary>Builds a <see cref="DiagnosticLocation"/> for an element from its position in the tree.</summary>
internal static class ElementLocation
{
    public static DiagnosticLocation For(IsoElement element, string? filePath = null)
    {
        var segments = new List<string>();
        for (var current = element; current is not null; current = current.Parent)
        {
            if (current.Parent is null)
            {
                segments.Add(current.ElementCode);
                break;
            }

            var index = 0;
            foreach (var sibling in current.Parent.GetChildElements())
            {
                if (ReferenceEquals(sibling, current))
                {
                    break;
                }

                if (string.Equals(sibling.ElementCode, current.ElementCode, System.StringComparison.Ordinal))
                {
                    index++;
                }
            }

            segments.Add(current.ElementCode + "[" + index.ToString(CultureInfo.InvariantCulture) + "]");
        }

        segments.Reverse();
        var id = (element as IIsoIdentifiable)?.Id;
        return new DiagnosticLocation(filePath, ElementPath: string.Join("/", segments), ElementId: id);
    }

    public static string Describe(IsoElement element)
    {
        var sb = new StringBuilder(element.ElementCode);
        if (element is IIsoIdentifiable { Id: { } id })
        {
            sb.Append(' ').Append(id.ToString());
        }

        return sb.ToString();
    }
}
