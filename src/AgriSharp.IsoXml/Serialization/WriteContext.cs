using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>Options for writing one XML file.</summary>
/// <param name="Normalize">Whether elements are written in canonical order and values in canonical form.</param>
/// <param name="DropUnknownContent">Whether unknown attributes and elements are left out.</param>
/// <param name="Version">The version to write; required for files other than <c>TASKDATA.XML</c>.</param>
/// <param name="FilePath">The path of the file, for diagnostics.</param>
/// <param name="TopLevelChildren">The known children of the root element to write instead of its own, if given.</param>
/// <param name="TopLevelSequence">
/// All children of the root element to write, in order, if given: elements and unknown elements (<c>XElement</c>).
/// Elements added through the API with <c>AddUnknownElement</c> follow them.
/// </param>
/// <param name="Placement">Where top-level elements are placed, for diagnostics about elements of external files.</param>
internal sealed record XmlWriteOptions(
    bool Normalize = false,
    bool DropUnknownContent = false,
    IsoVersion? Version = null,
    string? FilePath = null,
    IReadOnlyList<IsoElement>? TopLevelChildren = null,
    IElementPlacement? Placement = null,
    IReadOnlyList<object>? TopLevelSequence = null);

/// <summary>State while writing one XML file.</summary>
internal sealed class WriteContext(IsoVersion version, XmlWriteOptions options, IsoElement? fileRoot = null) : IStructureReporter
{
    public bool IsWriting => true;

    public IsoVersion Version { get; } = version;

    public XmlWriteOptions Options { get; } = options;

    /// <summary>The root element of the file being written.</summary>
    public IsoElement? FileRoot { get; } = fileRoot;

    public bool Preserve => !Options.Normalize;

    public bool WritesTypedValue(IsoElement element, string attribute) => ValueWriter.KeptRaw(element, attribute, Preserve) is null;

    public List<Diagnostic> Diagnostics { get; } = [];

    public void Report(IsoElement element, DiagnosticDescriptor descriptor, params object?[] args)
    {
        Diagnostics.Add(Diagnostic.Create(descriptor, element, ElementLocation.For(element, Options.FilePath, Options.Placement), args));
    }

    public void ReportNotInVersion(IsoElement element, string what, IsoVersion since)
    {
        Report(element, IsoXmlDiagnostics.NotDefinedInVersion, what, (int)Version, (int)since);
    }

    public void ReportRemovedInVersion(IsoElement element, string what, IsoVersion until)
    {
        Report(element, IsoXmlDiagnostics.RemovedInVersion, what, (int)Version, (int)until);
    }
}

/// <summary>Where the top-level elements of a set are placed: in <c>TASKDATA.XML</c> or in an external file.</summary>
internal interface IElementPlacement
{
    /// <summary>
    /// The file of a top-level element (attached to the root) with the element's position among the elements of the
    /// same code in that file; <see langword="null"/> if the element is not known.
    /// </summary>
    ExternalLocation? Locate(IsoElement topLevel);
}

/// <summary>The position of a top-level element in its file.</summary>
/// <param name="FilePath">The path of the external file, or <see langword="null"/> for the root's own file.</param>
/// <param name="Index">The position among the elements of the same code in that file.</param>
internal readonly record struct ExternalLocation(string? FilePath, int Index);

/// <summary>Builds a <see cref="DiagnosticLocation"/> for an element from its position in the tree.</summary>
internal static class ElementLocation
{
    /// <param name="element">The element.</param>
    /// <param name="filePath">The path of the file of the root element.</param>
    /// <param name="placement">Where top-level elements are placed, if some may be in external files.</param>
    public static DiagnosticLocation For(IsoElement element, string? filePath = null, IElementPlacement? placement = null)
    {
        var segments = new List<string>();
        for (var current = element; current is not null; current = current.Parent)
        {
            if (current.Parent is null)
            {
                segments.Add(current.ElementCode);
                break;
            }

            if (current.Parent.Parent is null && placement?.Locate(current) is { } located)
            {
                segments.Add(current.ElementCode + "[" + located.Index.ToString(CultureInfo.InvariantCulture) + "]");
                if (located.FilePath is not null)
                {
                    segments.Add(IsoExternalFileContents.XmlName);
                    filePath = located.FilePath;
                    break;
                }

                continue;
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
        var id = element.ReferenceId;
        return new DiagnosticLocation(filePath, ElementPath: string.Join("/", segments), ElementId: id);
    }

    /// <summary>" of " and the element's ID, if it has one: for messages whose attribute name already names the element.</summary>
    public static string OfId(IsoElement element) => element.ReferenceId is { } id ? " of " + id : string.Empty;

    public static string Describe(IsoElement element)
    {
        var sb = new StringBuilder(element.ElementCode);
        if (element.ReferenceId is { } id)
        {
            sb.Append(' ').Append(id.ToString());
        }

        return sb.ToString();
    }
}
