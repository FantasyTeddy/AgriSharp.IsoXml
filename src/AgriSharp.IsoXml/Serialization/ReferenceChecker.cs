using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>
/// Checks the references of a tree before it is saved, as the saved files will hold them, without changing them: IDs
/// used twice, references to IDs that do not exist, name another element type or match only numerically, and
/// references to elements that are not part of the tree.
/// </summary>
internal sealed class ReferenceChecker : IReferenceVisitor
{
    private readonly IdIndex _index;

    private ReferenceChecker(IdIndex index) => _index = index;

    /// <param name="root">The root of the tree.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <param name="filePath">The path of the root's file.</param>
    /// <param name="placement">Where top-level elements are placed, if some are written to external files.</param>
    /// <param name="other">The root of a second file saved with the tree, and its path: the link list.</param>
    /// <param name="preserve">Whether IDs and references are written in the spelling they were read in.</param>
    public static void Check(
        IsoElement root, List<Diagnostic> diagnostics, string? filePath, IElementPlacement? placement, (IsoElement Root, string Path)? other, bool preserve)
    {
        var index = new IdIndex(root, diagnostics, filePath, placement, other, preserve);
        var checker = new ReferenceChecker(index);
        foreach (var element in index.Elements)
        {
            element.VisitReferences(checker);
        }
    }

    public Ref<T>? Visit<T>(IsoElement owner, string attribute, Ref<T>? reference)
        where T : IsoElement
    {
        if (reference is null)
        {
            return reference;
        }

        if (reference.Target is { } target)
        {
            CheckResolved(owner, attribute, target);
        }
        else
        {
            CheckUnresolved<T>(owner, attribute, reference.Id!.Value);
        }

        return reference;
    }

    private void CheckResolved(IsoElement owner, string attribute, IsoElement target)
    {
        // A target without an ID is reported when the reference is written.
        if (ValueWriter.ReferenceText(owner, attribute, target, _index.Preserve) is not { } written)
        {
            return;
        }

        if (!_index.Contains(target))
        {
            _index.Report(IsoXmlDiagnostics.ReferenceOutsideSet, owner, attribute, target.ElementCode, written);
        }
        else if (!_index.HasText(written))
        {
            // The kept spelling names the target only by its number. (A spelling that names another element exactly
            // is reported on that element, as an ID used twice or one that differs only in spelling.)
            _index.Report(IsoXmlDiagnostics.ReferenceMatchedNumerically, owner, attribute, written, _index.IdText(target));
        }
    }

    private void CheckUnresolved<T>(IsoElement owner, string attribute, IsoId id)
        where T : IsoElement
    {
        var text = (_index.Preserve ? owner.GetRawValue(attribute) : null) ?? id.ToString();
        if (_index.Find(text, id, out var numerically) is not { } found)
        {
            _index.Report(IsoXmlDiagnostics.UnresolvedReference, owner, attribute, text);
        }
        else if (found is not T)
        {
            _index.Report(IsoXmlDiagnostics.ReferenceTypeMismatch, owner, attribute, text, found.ElementCode, IdIndex.CodeOf<T>());
        }
        else if (numerically)
        {
            _index.Report(IsoXmlDiagnostics.ReferenceMatchedNumerically, owner, attribute, text, _index.IdText(found));
        }
    }
}
