using System.Globalization;
using System.Xml;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Internal;

/// <summary>
/// Passes an XML reader through and refuses a file whose elements are nested more than <see cref="MaxLevels"/> deep.
/// The time to load unknown content, and the indentation a save writes, grow with the square of its depth, so a small
/// file could otherwise take minutes to load and gigabytes to save. The limit is the library's: the standard's own
/// elements nest a few levels deep.
/// </summary>
/// <param name="inner">The reader, which this one disposes.</param>
/// <param name="subject">How the exception's message names the file, e.g. "The file".</param>
/// <param name="filePath">The path of the file for the exception's location.</param>
internal sealed class NestingLimitReader(XmlReader inner, string subject, string? filePath) : XmlReader, IXmlLineInfo
{
    /// <summary>The most levels of elements a file may have, the root included.</summary>
    public const int MaxLevels = 256;

    public override int AttributeCount => inner.AttributeCount;

    public override string BaseURI => inner.BaseURI;

    public override int Depth => inner.Depth;

    public override bool EOF => inner.EOF;

    public override bool IsEmptyElement => inner.IsEmptyElement;

    public override string LocalName => inner.LocalName;

    public override string NamespaceURI => inner.NamespaceURI;

    public override XmlNameTable NameTable => inner.NameTable;

    public override XmlNodeType NodeType => inner.NodeType;

    public override string Prefix => inner.Prefix;

    public override ReadState ReadState => inner.ReadState;

    public override string Value => inner.Value;

    public override string XmlLang => inner.XmlLang;

    public override XmlSpace XmlSpace => inner.XmlSpace;

    public int LineNumber => (inner as IXmlLineInfo)?.LineNumber ?? 0;

    public int LinePosition => (inner as IXmlLineInfo)?.LinePosition ?? 0;

    public bool HasLineInfo() => inner is IXmlLineInfo info && info.HasLineInfo();

    public override bool Read()
    {
        var read = inner.Read();
        if (read && inner.NodeType == XmlNodeType.Element && inner.Depth >= MaxLevels)
        {
            throw new IsoXmlFormatException(
                $"{subject} nests elements more than {MaxLevels.ToString(CultureInfo.InvariantCulture)} levels deep at line {LineNumber.ToString(CultureInfo.InvariantCulture)}; such a file is not read for security reasons.",
                new DiagnosticLocation(filePath, LineNumber, LinePosition));
        }

        return read;
    }

    public override string GetAttribute(int i) => inner.GetAttribute(i);

    public override string? GetAttribute(string name) => inner.GetAttribute(name);

    public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);

    public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);

    public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);

    public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);

    public override bool MoveToElement() => inner.MoveToElement();

    public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();

    public override bool MoveToNextAttribute() => inner.MoveToNextAttribute();

    public override bool ReadAttributeValue() => inner.ReadAttributeValue();

    public override void ResolveEntity() => inner.ResolveEntity();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
