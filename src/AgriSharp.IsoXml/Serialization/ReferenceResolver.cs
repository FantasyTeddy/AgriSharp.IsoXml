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

    private ReferenceResolver(List<Diagnostic> diagnostics, string? filePath, IElementPlacement? placement)
    {
        _diagnostics = diagnostics;
        _filePath = filePath;
        _placement = placement;
    }

    /// <param name="root">The root of the tree.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <param name="filePath">The path of the root's file.</param>
    /// <param name="placement">Where top-level elements are placed, if some are in external files.</param>
    public static void Resolve(IsoElement root, List<Diagnostic> diagnostics, string? filePath = null, IElementPlacement? placement = null)
    {
        var resolver = new ReferenceResolver(diagnostics, filePath, placement);
        var elements = new List<IsoElement>();
        Collect(root, elements);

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
        where T : IsoElement, IIsoIdentifiable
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
        where T : IsoElement, IIsoIdentifiable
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
        if (element is not IIsoIdentifiable { Id: { } id })
        {
            return;
        }

        var text = IdText(element);
        if (_byText.TryGetValue(text, out _))
        {
            _diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DuplicateId, ElementLocation.For(element, _filePath, _placement), text));
            return;
        }

        _byText.Add(text, element);

        if (_byNumber.TryGetValue(id, out var first))
        {
            _diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.IdsDifferOnlyInSpelling, ElementLocation.For(element, _filePath, _placement), text, IdText(first)));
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
        _diagnostics.Add(Diagnostic.Create(descriptor, ElementLocation.For(owner, _filePath, _placement), all));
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
