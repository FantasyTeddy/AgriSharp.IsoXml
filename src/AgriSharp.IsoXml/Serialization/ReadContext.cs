using System.Collections.Generic;
using System.Text;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>An attribute the model does not define, preserved for writing.</summary>
internal sealed record UnknownAttribute(string Prefix, string LocalName, string NamespaceUri, string Value)
{
    public const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    public bool IsNamespaceDeclaration => NamespaceUri == XmlnsNamespace;

    public string DisplayName => Prefix.Length > 0 ? Prefix + ":" + LocalName : LocalName;

    public XName Name => XName.Get(LocalName, NamespaceUri);
}

/// <summary>Visits every reference property of an element; used for resolving, remapping and searching references.</summary>
internal interface IReferenceVisitor
{
    /// <summary>Visits one reference and returns the value to store back in the property.</summary>
    Ref<T>? Visit<T>(IsoElement owner, string attribute, Ref<T>? reference)
        where T : IsoElement;
}

/// <summary>State while reading one XML file: diagnostics and the current position.</summary>
internal sealed class ReadContext(string? filePath, IsoVersion version = IsoVersion.V4) : IStructureReporter
{
    private readonly List<Frame> _stack = [];

    /// <summary>The version of the file, whose rules the structural checks apply; TASKDATA.XML sets it from its root.</summary>
    public IsoVersion Version { get; set; } = version;

    public bool IsWriting => false;

    // The checks of an element run before it is left, so the current position is the element's.
    void IStructureReporter.Report(IsoElement element, DiagnosticDescriptor descriptor, params object?[] args) => Report(descriptor, args);

    public List<Diagnostic> Diagnostics { get; } = [];

    public string? FilePath { get; } = filePath;

    public void Enter(string code, int line, int column)
    {
        string segment;
        if (_stack.Count == 0)
        {
            segment = code;
        }
        else
        {
            var counts = _stack[^1].ChildCounts ??= new Dictionary<string, int>(System.StringComparer.Ordinal);
            counts.TryGetValue(code, out var index);
            counts[code] = index + 1;
            segment = code + "[" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
        }

        _stack.Add(new Frame(segment, line, column));
    }

    public void Exit() => _stack.RemoveAt(_stack.Count - 1);

    public DiagnosticLocation CurrentLocation
    {
        get
        {
            if (_stack.Count == 0)
            {
                return new DiagnosticLocation(FilePath);
            }

            var sb = new StringBuilder();
            foreach (var frame in _stack)
            {
                sb.Append(sb.Length > 0 ? "/" : string.Empty).Append(frame.Segment);
            }

            var current = _stack[^1];
            return new DiagnosticLocation(FilePath, current.Line > 0 ? current.Line : null, current.Column > 0 ? current.Column : null, sb.ToString());
        }
    }

    public void Report(DiagnosticDescriptor descriptor, params object?[] args)
    {
        Diagnostics.Add(Diagnostic.Create(descriptor, CurrentLocation, args));
    }

    /// <summary>Keeps <paramref name="text"/> if it differs from the canonical form of the parsed value.</summary>
    public static void KeepRawIfDifferent(IsoElement element, string attribute, string text, string canonical)
    {
        if (!string.Equals(text, canonical, System.StringComparison.Ordinal))
        {
            element.SetRawValue(attribute, text);
        }
    }

    /// <summary>Keeps the text of a value that cannot be parsed and reports it.</summary>
    public void ReportInvalid(IsoElement element, string attribute, string text, string typeName)
    {
        element.SetRawValue(attribute, text);
        Report(IsoXmlDiagnostics.InvalidAttributeValue, text, element.AttributeName(attribute), typeName);
    }

    private sealed class Frame(string segment, int line, int column)
    {
        public string Segment { get; } = segment;

        public int Line { get; } = line;

        public int Column { get; } = column;

        public Dictionary<string, int>? ChildCounts { get; set; }
    }
}
