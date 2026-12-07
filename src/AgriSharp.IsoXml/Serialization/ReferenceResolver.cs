using System;
using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>
/// Resolves all unresolved references in a tree. The ID indexes are built for one pass and then
/// discarded, so there is no permanent index to keep up to date.
/// </summary>
/// <remarks>
/// XML matches IDs by their exact text, so <c>CTR1</c> and <c>CTR01</c> are different IDs. A reference is
/// therefore first looked up by its exact text. Only if that fails is it matched by type code and number;
/// such a match resolves the reference but is reported, because software that compares IDs as text would
/// treat the reference as broken.
/// </remarks>
internal sealed class ReferenceResolver : IReferenceVisitor
{
    private readonly Dictionary<string, IsoElement> _byText = new(StringComparer.Ordinal);
    private readonly Dictionary<IsoId, IsoElement> _byNumber = [];
    private readonly List<Diagnostic> _diagnostics;
    private readonly string? _filePath;
    private readonly IElementPlacement? _placement;
    private readonly (IsoElement Root, string Path)? _other;

    private ReferenceResolver(List<Diagnostic> diagnostics, string? filePath, IElementPlacement? placement, (IsoElement Root, string Path)? other)
    {
        _other = other;
        _diagnostics = diagnostics;
        _filePath = filePath;
        _placement = placement;
    }

    /// <param name="root">The root of the tree.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <param name="filePath">The path of the root's file.</param>
    /// <param name="placement">Where top-level elements are placed, if some are in external files.</param>
    /// <param name="other">
    /// The root of a second file whose references are resolved together with the tree's, and its path: the link list.
    /// </param>
    public static void Resolve(
        IsoElement root, List<Diagnostic> diagnostics, string? filePath = null, IElementPlacement? placement = null, (IsoElement Root, string Path)? other = null)
    {
        var resolver = new ReferenceResolver(diagnostics, filePath, placement, other);
        var elements = new List<IsoElement>();
        Collect(root, elements);
        if (other is { } second)
        {
            Collect(second.Root, elements);
        }

        foreach (var element in elements)
        {
            resolver.Index(element);
        }

        foreach (var element in elements)
        {
            element.VisitReferences(resolver);
        }
    }

    public Ref<T>? Visit<T>(IsoElement owner, string attribute, Ref<T>? reference)
        where T : IsoElement
    {
        if (reference is null || reference.IsResolved)
        {
            return reference;
        }

        var id = reference.Id!.Value;
        var text = owner.GetRawValue(attribute) ?? id.ToString();

        if (_byText.TryGetValue(text, out var exact))
        {
            return Accept(exact, owner, attribute, reference, text);
        }

        if (_byNumber.TryGetValue(id, out var numeric))
        {
            var resolved = Accept(numeric, owner, attribute, reference, text);
            if (resolved.IsResolved)
            {
                Report(IsoXmlDiagnostics.ReferenceMatchedNumerically, owner, attribute, text, IdText(numeric));
            }

            return resolved;
        }

        Report(IsoXmlDiagnostics.UnresolvedReference, owner, attribute, text);
        return reference;
    }

    private Ref<T> Accept<T>(IsoElement found, IsoElement owner, string attribute, Ref<T> reference, string text)
        where T : IsoElement
    {
        if (found is T target)
        {
            return Ref.To(target);
        }

        Report(IsoXmlDiagnostics.ReferenceTypeMismatch, owner, attribute, text, found.ElementCode, typeof(T).Name);
        return reference;
    }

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

    /// <summary>The ID as written in the file, or its canonical form for IDs set in code.</summary>
    private static string IdText(IsoElement element) => element.FormatIdForReference(preserve: true) ?? string.Empty;

    private void Report(DiagnosticDescriptor descriptor, IsoElement owner, string attribute, params object?[] args)
    {
        var all = new object?[args.Length + 2];
        all[0] = owner.ElementCode;
        all[1] = attribute;
        args.CopyTo(all, 2);
        _diagnostics.Add(Diagnostic.Create(descriptor, LocationOf(owner), all));
    }

    /// <summary>Where an element is: in the second file, or in the tree.</summary>
    private DiagnosticLocation LocationOf(IsoElement element)
    {
        var root = element;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        return _other is { } other && ReferenceEquals(root, other.Root)
            ? ElementLocation.For(element, other.Path)
            : ElementLocation.For(element, _filePath, _placement);
    }

    private static void Collect(IsoElement element, List<IsoElement> into)
    {
        into.Add(element);
        foreach (var child in element.GetChildElements())
        {
            Collect(child, into);
        }
    }
}
