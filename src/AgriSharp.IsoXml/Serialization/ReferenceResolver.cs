using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>
/// Resolves all unresolved references in a tree when it is loaded: by the exact text of the ID, else by its type code
/// and number, which is reported (see <see cref="IdIndex"/>).
/// </summary>
internal sealed class ReferenceResolver : IReferenceVisitor
{
    private readonly IdIndex _index;

    private ReferenceResolver(IdIndex index) => _index = index;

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
        var index = new IdIndex(root, diagnostics, filePath, placement, other, preserve: true);
        var resolver = new ReferenceResolver(index);
        foreach (var element in index.Elements)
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

        var text = owner.GetRawValue(attribute) ?? reference.Id!.Value.ToString();
        if (_index.Find(text, reference.Id!.Value, out var numerically) is not { } found)
        {
            _index.Report(IsoXmlDiagnostics.UnresolvedReference, owner, attribute, text);
            return reference;
        }

        if (found is not T target)
        {
            _index.Report(IsoXmlDiagnostics.ReferenceTypeMismatch, owner, attribute, text, found.ElementCode, IdIndex.CodeOf<T>());
            return reference;
        }

        if (numerically)
        {
            _index.Report(IsoXmlDiagnostics.ReferenceMatchedNumerically, owner, attribute, text, _index.IdText(found));
        }

        return Ref.To(target);
    }
}
