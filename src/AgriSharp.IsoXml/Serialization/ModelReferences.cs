using System.Collections.Generic;
using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>
/// The reference checks of a model that loading, validation and every save run: references by ID between elements and
/// the links by object ID within each device. Loading resolves the references; validation and saving check them as the
/// saved files would hold them, without changing them. A check added here is run by all of them.
/// </summary>
internal static class ModelReferences
{
    /// <summary>
    /// Resolves the references of a tree when it is read, checks the links within each device, and reports what is
    /// wrong with them.
    /// </summary>
    /// <param name="root">The root of the tree.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <param name="filePath">The path of the root's file.</param>
    /// <param name="placement">Where top-level elements are placed, if some are in external files.</param>
    /// <param name="other">The root of a second file read with the tree, and its path: the link list.</param>
    public static void Resolve(
        IsoTaskData root,
        List<Diagnostic> diagnostics,
        string? filePath = null,
        IElementPlacement? placement = null,
        (IsoElement Root, string Path)? other = null)
    {
        ReferenceResolver.Resolve(root, diagnostics, filePath, placement, other);
        CheckModel(root, diagnostics, filePath, placement);
    }

    /// <summary>
    /// Reports what is wrong with the references of a tree as a save writes them, and with the links within each
    /// device, without changing them.
    /// </summary>
    /// <param name="root">The root of the tree.</param>
    /// <param name="diagnostics">Receives the diagnostics.</param>
    /// <param name="filePath">The path of the root's file.</param>
    /// <param name="placement">Where top-level elements are placed, if some are written to external files.</param>
    /// <param name="other">The root of a second file saved with the tree, and its path: the link list.</param>
    /// <param name="preserve">Whether IDs and references are written in the spelling they were read in.</param>
    public static void Check(
        IsoTaskData root,
        List<Diagnostic> diagnostics,
        string? filePath,
        IElementPlacement? placement,
        (IsoElement Root, string Path)? other,
        bool preserve)
    {
        ReferenceChecker.Check(root, diagnostics, filePath, placement, other, preserve);
        CheckModel(root, diagnostics, filePath, placement);
    }

    // The checks that do not depend on how IDs are spelled, the same when reading and when writing.
    private static void CheckModel(
        IsoTaskData root, List<Diagnostic> diagnostics, string? filePath, IElementPlacement? placement) =>
        DeviceElementTreeBuilder.Check(root, element => ElementLocation.For(element, filePath, placement), diagnostics);
}
