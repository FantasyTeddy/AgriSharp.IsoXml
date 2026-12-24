using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>The result of reading one XML file.</summary>
internal sealed record XmlReadResult(IsoTaskData Root, IReadOnlyList<Diagnostic> Diagnostics);

/// <summary>
/// Reads and writes <c>TASKDATA.XML</c> synchronously from memory (files are loaded into memory
/// asynchronously by <see cref="TaskDataSet"/>, then parsed here).
/// </summary>
internal static class TaskDataXml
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

    public static XmlReadResult Read(string xml, string? filePath = null)
    {
        using var reader = new StringReader(xml);
        return Read(reader, filePath);
    }

    /// <summary>Parses a file and resolves the references within it.</summary>
    public static XmlReadResult Read(TextReader input, string? filePath = null)
    {
        var result = Parse(input, filePath);
        var diagnostics = new List<Diagnostic>(result.Diagnostics);
        ModelReferences.Resolve(result.Root, diagnostics, filePath);
        return new XmlReadResult(result.Root, diagnostics);
    }

    /// <summary>Parses a file without resolving references, which the caller does once for all files of a set.</summary>
    public static XmlReadResult Parse(TextReader input, string? filePath = null)
    {
        var (root, diagnostics) = ParseRoot(input, filePath, IsoTaskData.XmlName, () => new IsoTaskData());
        return new XmlReadResult(root, diagnostics);
    }

    /// <summary>Parses an external file (root <c>XFC</c>) without resolving references.</summary>
    /// <param name="input">The file.</param>
    /// <param name="filePath">Its path.</param>
    /// <param name="version">The version of the task data, whose rules apply to the file.</param>
    /// <param name="holdsTaskDataOnly">
    /// Whether the file is named for an element only <c>TASKDATA.XML</c> may hold (<c>AFE</c> or <c>TCC</c> and five
    /// digits); then both kinds are read as such, otherwise they are unknown elements.
    /// </param>
    public static (IsoExternalFileContents Root, IReadOnlyList<Diagnostic> Diagnostics) ParseExternal(
        TextReader input, string filePath, IsoVersion version, bool holdsTaskDataOnly = false) =>
        ParseRoot(
            input,
            filePath,
            IsoExternalFileContents.XmlName,
            () => new IsoExternalFileContents(),
            version,
            holdsTaskDataOnly);

    /// <summary>Parses a link list (<c>LINKLIST.XML</c>) without resolving references.</summary>
    public static (IsoLinkList Root, IReadOnlyList<Diagnostic> Diagnostics) ParseLinkList(TextReader input, string filePath) =>
        ParseRoot(input, filePath, IsoLinkList.XmlName, () => new IsoLinkList());

    private static (T Root, IReadOnlyList<Diagnostic> Diagnostics) ParseRoot<T>(
        TextReader input,
        string? filePath,
        string rootName,
        Func<T> create,
        IsoVersion version = IsoVersion.V4,
        bool holdsTaskDataOnly = false)
        where T : IsoElement
    {
        var context = new ReadContext(filePath, version) { ReadsTaskDataOnlyElements = holdsTaskDataOnly };
        if (input.Peek() < 0)
        {
            // Empty, or only a byte order mark: an XML reader would say "root element is missing", without a position.
            throw new IsoXmlFormatException("The file is empty.", new DiagnosticLocation(filePath));
        }

        try
        {
            using var reader = new NestingLimitReader(XmlReader.Create(input, ReaderSettings), "The file", filePath);
            reader.MoveToContent();
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(reader.LocalName, rootName, StringComparison.Ordinal))
            {
                throw new IsoXmlFormatException(
                    $"The root element is '{reader.LocalName}', expected '{rootName}'.",
                    LocationOf(reader, filePath));
            }

            var root = create();
            ReadElement(reader, root, context);
            return (root, context.Diagnostics);
        }
        catch (XmlException ex)
        {
            throw new IsoXmlFormatException(XmlErrors.Message("The file", ex), XmlErrors.Location(filePath, ex), ex);
        }
    }

    /// <summary>
    /// Writes one XML file with <paramref name="root"/> as its root element. The version is the root's for
    /// <c>TASKDATA.XML</c>, and must be given in <paramref name="options"/> for other files.
    /// </summary>
    public static IReadOnlyList<Diagnostic> Write(IsoElement root, Stream output, XmlWriteOptions? options = null)
    {
        options ??= new XmlWriteOptions();
        var version = options.Version
            ?? (root is IsoTaskData { VersionMajor: IsoVersion.V3 or IsoVersion.V4 } taskData ? taskData.VersionMajor : IsoVersion.V4);
        var context = new WriteContext(version, options, root);

        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\r\n",
            CloseOutput = false,
        };

        using (var writer = XmlWriter.Create(output, settings))
        {
            writer.WriteStartDocument();
            WriteElement(writer, root, context);
            writer.WriteEndDocument();
        }

        return context.Diagnostics;
    }

    /// <summary>
    /// Writes one XML file into nothing: its diagnostics are exactly those of writing it, including the structural
    /// checks, which run as each element is written.
    /// </summary>
    public static IReadOnlyList<Diagnostic> Check(IsoElement root, XmlWriteOptions options) => Write(root, Stream.Null, options);

    /// <summary>
    /// Writes task data as a string, with the diagnostics a save reports for it: those of writing it, and those of the
    /// references and the links within devices, as <see cref="ModelReferences.Check"/> adds them.
    /// </summary>
    public static string WriteToString(IsoTaskData root, XmlWriteOptions? options, out IReadOnlyList<Diagnostic> diagnostics)
    {
        using var stream = new MemoryStream();
        var written = new List<Diagnostic>(Write(root, stream, options));
        ModelReferences.Check(root, written, options?.FilePath, options?.Placement, other: null, preserve: !(options?.Normalize ?? false));
        diagnostics = written;
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // ---- Reading ------------------------------------------------------------------------------

    private static void ReadElement(XmlReader reader, IsoElement element, ReadContext context)
    {
        var lineInfo = reader as IXmlLineInfo;
        context.Enter(element.ElementCode, lineInfo?.LineNumber ?? 0, lineInfo?.LinePosition ?? 0);

        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (reader.NamespaceURI.Length == 0 && element.ReadAttribute(reader.LocalName, reader.Value, context))
                {
                    continue;
                }

                var unknown = new UnknownAttribute(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value);
                element.AddUnknownAttribute(unknown);
                if (!unknown.IsNamespaceDeclaration && !string.Equals(unknown.Prefix, "xsi", StringComparison.Ordinal))
                {
                    context.Report(IsoXmlDiagnostics.UnknownAttribute, unknown.DisplayName, element.ElementCode);
                }
            }
            while (reader.MoveToNextAttribute());

            reader.MoveToElement();
        }

        element.ReportMissingRequiredAttributes(context);
        if (element is IsoTaskData { VersionMajor: IsoVersion.V3 or IsoVersion.V4 } taskData)
        {
            context.Version = taskData.VersionMajor;
        }

        if (reader.IsEmptyElement)
        {
            reader.Read();
            element.CheckStructure(context);
            context.Exit(element);
            return;
        }

        var depth = reader.Depth;
        reader.Read();
        while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth) && !reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            var child = element.CreateChildElement(reader.LocalName);
            if (element is IsoExternalFileContents
                && child is IsoAttachedFile or IsoTaskControllerCapabilities
                && !context.ReadsTaskDataOnlyElements)
            {
                child = null;
            }

            if (child is null)
            {
                context.Report(IsoXmlDiagnostics.UnknownElement, reader.LocalName, element.ElementCode);
                element.AddUnknownChild((XElement)XNode.ReadFrom(reader));
                continue;
            }

            element.AttachChild(child);
            element.RecordChildSlot(child.ElementCode);
            ReadElement(reader, child, context);
        }

        reader.Read(); // the end tag of this element
        element.CheckStructure(context);
        context.Exit(element);
    }

    private static DiagnosticLocation LocationOf(XmlReader reader, string? filePath)
    {
        return reader is IXmlLineInfo { } info && info.HasLineInfo()
            ? new DiagnosticLocation(filePath, info.LineNumber, info.LinePosition)
            : new DiagnosticLocation(filePath);
    }

    // ---- Writing ------------------------------------------------------------------------------

    private static void WriteElement(XmlWriter writer, IsoElement element, WriteContext context)
    {
        if (element.ElementSince > context.Version)
        {
            context.ReportNotInVersion(element, "Element " + element.ElementCode, element.ElementSince);
        }

        writer.WriteStartElement(element.ElementCode);

        var keepUnknown = !context.Options.DropUnknownContent;
        if (keepUnknown)
        {
            // Namespace declarations first, so that prefixed attributes (xsi:...) find their prefix.
            foreach (var attribute in element.UnknownAttributes)
            {
                if (attribute.IsNamespaceDeclaration && attribute.Prefix.Length > 0)
                {
                    writer.WriteAttributeString("xmlns", attribute.LocalName, UnknownAttribute.XmlnsNamespace, attribute.Value);
                }
            }
        }

        element.WriteAttributes(writer, context);
        element.CheckStructure(context);

        if (keepUnknown)
        {
            foreach (var attribute in element.UnknownAttributes)
            {
                if (!attribute.IsNamespaceDeclaration)
                {
                    // Attributes added through the API have no prefix; the writer then finds or declares one.
                    var prefix = attribute.Prefix.Length > 0 ? attribute.Prefix : null;
                    writer.WriteAttributeString(prefix, attribute.LocalName, attribute.NamespaceUri, attribute.Value);
                }
            }
        }

        WriteChildren(writer, element, context);
        writer.WriteEndElement();
    }

    private static void WriteChildren(XmlWriter writer, IsoElement element, WriteContext context)
    {
        var keepUnknown = !context.Options.DropUnknownContent;
        if (ReferenceEquals(element, context.FileRoot) && context.Options.TopLevelSequence is { } sequence)
        {
            foreach (var entry in sequence)
            {
                if (entry is IsoElement child)
                {
                    WriteElement(writer, child, context);
                }
                else if (keepUnknown)
                {
                    ((XElement)entry).WriteTo(writer);
                }
            }

            WriteAddedUnknownElements(writer, element, keepUnknown);
            return;
        }

        var order = element.ChildOrder;
        var children = ReferenceEquals(element, context.FileRoot) && context.Options.TopLevelChildren is { } topLevel
            ? topLevel
            : element.GetChildElements();

        if (order is null || !context.Preserve)
        {
            foreach (var child in children)
            {
                WriteElement(writer, child, context);
            }

            if (order is not null && keepUnknown)
            {
                foreach (var entry in order)
                {
                    (entry as XElement)?.WriteTo(writer);
                }
            }

            WriteAddedUnknownElements(writer, element, keepUnknown);
            return;
        }

        // Preserve: fill the recorded slots from each child list in list order, keep unknown
        // elements where they were, then append children that did not fit into a slot.
        var queues = new Dictionary<string, Queue<IsoElement>>(StringComparer.Ordinal);
        foreach (var child in children)
        {
            if (!queues.TryGetValue(child.ElementCode, out var queue))
            {
                queues.Add(child.ElementCode, queue = new Queue<IsoElement>());
            }

            queue.Enqueue(child);
        }

        foreach (var entry in order)
        {
            if (entry is XElement unknown)
            {
                if (keepUnknown)
                {
                    unknown.WriteTo(writer);
                }
            }
            else if (queues.TryGetValue((string)entry, out var queue) && queue.Count > 0)
            {
                WriteElement(writer, queue.Dequeue(), context);
            }
        }

        foreach (var child in children)
        {
            if (queues.TryGetValue(child.ElementCode, out var queue) && queue.Count > 0 && ReferenceEquals(queue.Peek(), child))
            {
                WriteElement(writer, queue.Dequeue(), context);
            }
        }

        WriteAddedUnknownElements(writer, element, keepUnknown);
    }

    private static void WriteAddedUnknownElements(XmlWriter writer, IsoElement element, bool keepUnknown)
    {
        if (!keepUnknown)
        {
            return;
        }

        foreach (var added in element.AddedUnknownElements)
        {
            added.WriteTo(writer);
        }
    }
}
