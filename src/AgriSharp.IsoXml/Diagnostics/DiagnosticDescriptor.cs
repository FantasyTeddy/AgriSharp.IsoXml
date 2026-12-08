using System;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>How serious a diagnostic is.</summary>
public enum DiagnosticSeverity
{
    /// <summary>Information, e.g. preserved unknown content or a lossless change.</summary>
    Info,

    /// <summary>A likely problem that does not make the data invalid.</summary>
    Warning,

    /// <summary>The data violates the standard or could not be processed.</summary>
    Error,
}

/// <summary>The kind of check that produced a diagnostic.</summary>
public enum DiagnosticCategory
{
    /// <summary>Types, value ranges, required attributes and allowed children for each version.</summary>
    Structure,

    /// <summary>IDs and references between elements.</summary>
    Reference,

    /// <summary>
    /// Rules about meaning that the schema cannot express, such as a grid file's size matching the grid's layout. Checked
    /// by <see cref="TaskDataSet.ValidateAsync"/>.
    /// </summary>
    Semantic,

    /// <summary>Known quirks of terminals and other software.</summary>
    Compatibility,

    /// <summary>The files of a set: which files belong to it, their names, encoding and whether they can be read.</summary>
    Files,

    /// <summary>Reading a DDI data dictionary, such as the isobus.net export.</summary>
    DataDictionary,

    /// <summary>
    /// Converting a set to another ISOXML version with <see cref="TaskDataSet.ConvertAsync"/>, or previewing it with
    /// <see cref="TaskDataSet.PreviewConversionAsync"/>.
    /// </summary>
    Conversion,
}

/// <summary>
/// Describes one kind of diagnostic: its stable ID, title, default severity and category.
/// The built-in descriptors are listed in <see cref="IsoXmlDiagnostics"/>.
/// </summary>
public sealed class DiagnosticDescriptor
{
    /// <summary>Creates a descriptor.</summary>
    /// <param name="id">A stable ID such as <c>ISOX2001</c>; IDs of the library start with <c>ISOX</c>.</param>
    /// <param name="title">A short, fixed title.</param>
    /// <param name="messageFormat">A composite format string for the message, e.g. <c>"'{0}' does not exist."</c></param>
    /// <param name="defaultSeverity">The severity its diagnostics are reported with.</param>
    /// <param name="category">The kind of check.</param>
    public DiagnosticDescriptor(
        string id,
        string title,
        string messageFormat,
        DiagnosticSeverity defaultSeverity,
        DiagnosticCategory category)
        : this(id, title, messageFormat, defaultSeverity, category, null)
    {
    }

    /// <summary>Creates a descriptor with a link to its documentation.</summary>
    /// <param name="id">A stable ID such as <c>ISOX2001</c>; IDs of the library start with <c>ISOX</c>.</param>
    /// <param name="title">A short, fixed title.</param>
    /// <param name="messageFormat">A composite format string for the message, e.g. <c>"'{0}' does not exist."</c></param>
    /// <param name="defaultSeverity">The severity its diagnostics are reported with.</param>
    /// <param name="category">The kind of check.</param>
    /// <param name="helpLink">The page that explains the diagnostic, or <see langword="null"/> if there is none.</param>
    public DiagnosticDescriptor(
        string id,
        string title,
        string messageFormat,
        DiagnosticSeverity defaultSeverity,
        DiagnosticCategory category,
        Uri? helpLink)
    {
        Guard.NotNull(id);
        Guard.NotNull(title);
        Guard.NotNull(messageFormat);
        Id = id;
        Title = title;
        MessageFormat = messageFormat;
        DefaultSeverity = defaultSeverity;
        Category = category;
        HelpLink = helpLink;
    }

    /// <summary>The stable ID, e.g. <c>ISOX2001</c>.</summary>
    public string Id { get; }

    /// <summary>A short, fixed title.</summary>
    public string Title { get; }

    /// <summary>The composite format string used to build messages.</summary>
    public string MessageFormat { get; }

    /// <summary>
    /// The severity its diagnostics are reported with. The library reports every diagnostic with the default severity of
    /// its descriptor.
    /// </summary>
    public DiagnosticSeverity DefaultSeverity { get; }

    /// <summary>The kind of check.</summary>
    public DiagnosticCategory Category { get; }

    /// <summary>
    /// The page that explains the diagnostic, or <see langword="null"/> if there is none. For the built-in descriptors it
    /// is their entry in <c>docs/diagnostics.md</c> of the library's repository, at the version of the library the app
    /// uses, e.g. <c>https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/v0.3.0/docs/diagnostics.md#isox2001</c>; for
    /// a prerelease version, the page on the main branch.
    /// </summary>
    public Uri? HelpLink { get; }

    /// <summary>
    /// Whether only loading reports diagnostics of this kind. They describe the source as it was read, such as its
    /// encoding, which files make up the set, a value that could not be read, or content the library does not know, so
    /// <see cref="TaskDataSet.ValidateAsync"/> cannot repeat them. To show one list for a loaded set, take the validation result and add the load diagnostics
    /// whose descriptor has this set. <see langword="false"/> for the descriptors of an application.
    /// </summary>
    public bool IsLoadOnly { get; internal init; }

    /// <summary>Returns the ID and title.</summary>
    public override string ToString() => Id + ": " + Title;
}
