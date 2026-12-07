using System;
using System.Collections.Generic;
using System.Reflection;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>
/// The IDs of a tree (and of a second file with it, the link list) for one pass of resolving or checking references,
/// and where its diagnostics go. Built for the pass and then discarded, so there is no permanent index to keep up to
/// date. Indexing reports IDs used twice and IDs that differ only in spelling.
/// </summary>
/// <remarks>
/// XML matches IDs by their exact text, so <c>CTR1</c> and <c>CTR01</c> are different IDs. An ID is therefore first
/// looked up by its exact text. Only if that fails is it matched by type code and number; such a match is reported,
/// because software that compares IDs as text would treat it as broken.
/// </remarks>
internal sealed class IdIndex
{
    private readonly Dictionary<string, IsoElement> _byText = new(StringComparer.Ordinal);
    private readonly Dictionary<IsoId, IsoElement> _byNumber = [];
    private readonly List<Diagnostic> _diagnostics;
    private readonly string? _filePath;
    private readonly IElementPlacement? _placement;
    private readonly (IsoElement Root, string Path)? _other;

    /// <param name="root">The root of the tree.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <param name="filePath">The path of the root's file.</param>
    /// <param name="placement">Where top-level elements are placed, if some are in external files.</param>
    /// <param name="other">The root of a second file indexed with the tree, and its path: the link list.</param>
    /// <param name="preserve">Whether IDs count in the spelling they were read in, or in their canonical form.</param>
    public IdIndex(
        IsoElement root, List<Diagnostic> diagnostics, string? filePath, IElementPlacement? placement, (IsoElement Root, string Path)? other, bool preserve)
    {
        Root = root;
        _diagnostics = diagnostics;
        _filePath = filePath;
        _placement = placement;
        _other = other;
        Preserve = preserve;
        Collect(root, Elements);
        if (other is { } second)
        {
            Collect(second.Root, Elements);
        }

        foreach (var element in Elements)
        {
            Index(element);
        }
    }

    /// <summary>The root of the tree.</summary>
    public IsoElement Root { get; }

    /// <summary>Whether IDs count in the spelling they were read in.</summary>
    public bool Preserve { get; }

    /// <summary>The elements of the tree, then those of the second file, in document order.</summary>
    public List<IsoElement> Elements { get; } = [];

    /// <summary>Whether an element is part of the tree or of the second file.</summary>
    public bool Contains(IsoElement element)
    {
        var root = RootOf(element);
        return ReferenceEquals(root, Root) || (_other is { } other && ReferenceEquals(root, other.Root));
    }

    /// <summary>Whether an ID text names an element by its exact text.</summary>
    public bool HasText(string text) => _byText.ContainsKey(text);

    /// <summary>The element an ID names: by its exact text, else by its type code and number.</summary>
    public IsoElement? Find(string text, IsoId id, out bool numerically)
    {
        numerically = false;
        if (_byText.TryGetValue(text, out var exact))
        {
            return exact;
        }

        numerically = _byNumber.TryGetValue(id, out var numeric);
        return numeric;
    }

    /// <summary>The element's ID as it counts: as read (when the spelling is kept), or canonical.</summary>
    public string IdText(IsoElement element) => element.FormatIdForReference(Preserve) ?? string.Empty;

    /// <summary>Reports a problem of a reference attribute; the arguments follow the element code and attribute name.</summary>
    public void Report(DiagnosticDescriptor descriptor, IsoElement owner, string attribute, params object?[] args)
    {
        var all = new object?[args.Length + 2];
        all[0] = owner.ElementCode;
        all[1] = attribute;
        args.CopyTo(all, 2);
        _diagnostics.Add(Diagnostic.Create(descriptor, LocationOf(owner), all));
    }

    /// <summary>The element code of the elements a reference type names, e.g. <c>CTR</c> for a customer.</summary>
    public static string CodeOf<T>()
        where T : IsoElement => ElementCodes<T>.Code;

    private void Index(IsoElement element)
    {
        if (element.ReferenceId is not { } id)
        {
            return;
        }

        var text = IdText(element);
        if (_byText.TryGetValue(text, out _))
        {
            _diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DuplicateId, LocationOf(element), text));
            return;
        }

        _byText.Add(text, element);

        if (_byNumber.TryGetValue(id, out var first))
        {
            _diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.IdsDifferOnlyInSpelling, LocationOf(element), text, IdText(first)));
        }
        else
        {
            _byNumber.Add(id, element);
        }
    }

    /// <summary>Where an element is: in the second file, or in the tree.</summary>
    private DiagnosticLocation LocationOf(IsoElement element) =>
        _other is { } other && ReferenceEquals(RootOf(element), other.Root)
            ? ElementLocation.For(element, other.Path)
            : ElementLocation.For(element, _filePath, _placement);

    private static IsoElement RootOf(IsoElement element)
    {
        var root = element;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        return root;
    }

    private static void Collect(IsoElement element, List<IsoElement> into)
    {
        into.Add(element);
        foreach (var child in element.GetChildElements())
        {
            Collect(child, into);
        }
    }

    private static class ElementCodes<T>
        where T : IsoElement
    {
        // A reference to several element types (IsoElement) has no code; the class name stands for it.
        public static readonly string Code = typeof(T).GetCustomAttribute<IsoElementAttribute>()?.Code ?? typeof(T).Name;
    }
}
