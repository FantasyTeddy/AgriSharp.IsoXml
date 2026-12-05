using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>
/// Resolves all unresolved references in a tree. The ID index is built for one pass and then
/// discarded, so there is no permanent index to keep up to date.
/// </summary>
internal sealed class ReferenceResolver : IReferenceVisitor
{
    private readonly Dictionary<IsoId, IsoElement> _index = [];
    private readonly List<Diagnostic> _diagnostics;
    private readonly string? _filePath;

    private ReferenceResolver(List<Diagnostic> diagnostics, string? filePath)
    {
        _diagnostics = diagnostics;
        _filePath = filePath;
    }

    public static void Resolve(IsoElement root, List<Diagnostic> diagnostics, string? filePath = null)
    {
        var resolver = new ReferenceResolver(diagnostics, filePath);
        var elements = new List<IsoElement>();
        Collect(root, elements);

        foreach (var element in elements)
        {
            if (element is IIsoIdentifiable { Id: { } id })
            {
                if (resolver._index.TryGetValue(id, out _))
                {
                    diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.DuplicateId, ElementLocation.For(element, filePath), id));
                }
                else
                {
                    resolver._index.Add(id, element);
                }
            }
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
        if (!_index.TryGetValue(id, out var found))
        {
            Report(IsoXmlDiagnostics.UnresolvedReference, owner, attribute, id);
            return reference;
        }

        if (found is T target)
        {
            return Ref.To(target);
        }

        Report(IsoXmlDiagnostics.ReferenceTypeMismatch, owner, attribute, id, found.ElementCode, typeof(T).Name);
        return reference;
    }

    private void Report(DiagnosticDescriptor descriptor, IsoElement owner, string attribute, params object?[] args)
    {
        var all = new object?[args.Length + 2];
        all[0] = owner.ElementCode;
        all[1] = attribute;
        args.CopyTo(all, 2);
        _diagnostics.Add(Diagnostic.Create(descriptor, ElementLocation.For(owner, _filePath), all));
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
