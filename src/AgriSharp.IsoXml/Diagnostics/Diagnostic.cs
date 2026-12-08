using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>Where a diagnostic was found. Every part is optional.</summary>
/// <param name="FilePath">The file within the task data set, e.g. <c>TASKDATA.XML</c>.</param>
/// <param name="Line">The 1-based line number.</param>
/// <param name="Column">The 1-based column number.</param>
/// <param name="ElementPath">The path of the element, e.g. <c>ISO11783_TaskData/TSK[3]</c>.</param>
/// <param name="ElementId">The ID of the element, if it has one.</param>
public sealed record DiagnosticLocation(
    string? FilePath = null,
    int? Line = null,
    int? Column = null,
    string? ElementPath = null,
    IsoId? ElementId = null)
{
    /// <summary>A location that carries no information.</summary>
    public static DiagnosticLocation None { get; } = new();

    /// <summary>Formats the location, e.g. <c>TASKDATA.XML(12,5) ISO11783_TaskData/TSK[3]</c>.</summary>
    public override string ToString()
    {
        var sb = new StringBuilder();
        if (FilePath is not null)
        {
            sb.Append(FilePath);
        }

        if (Line is { } line)
        {
            sb.Append('(').Append(line.ToString(CultureInfo.InvariantCulture));
            if (Column is { } column)
            {
                sb.Append(',').Append(column.ToString(CultureInfo.InvariantCulture));
            }

            sb.Append(')');
        }

        if (ElementPath is not null)
        {
            sb.Append(sb.Length > 0 ? " " : string.Empty).Append(ElementPath);
        }

        if (ElementId is { } id)
        {
            sb.Append(sb.Length > 0 ? " " : string.Empty).Append('[').Append(id.ToString()).Append(']');
        }

        return sb.ToString();
    }
}

/// <summary>A problem or notice reported by an operation.</summary>
public sealed class Diagnostic
{
    /// <summary>Creates a diagnostic.</summary>
    /// <param name="descriptor">What kind of problem this is.</param>
    /// <param name="severity">The effective severity.</param>
    /// <param name="message">The English message.</param>
    /// <param name="location">Where the problem was found.</param>
    /// <param name="arguments">The values the message was formatted from; none if omitted.</param>
    public Diagnostic(
        DiagnosticDescriptor descriptor, DiagnosticSeverity severity, string message, DiagnosticLocation location, IReadOnlyList<object?>? arguments = null)
    {
        Guard.NotNull(descriptor);
        Guard.NotNull(message);
        Guard.NotNull(location);
        Descriptor = descriptor;
        Severity = severity;
        Message = message;
        Location = location;
        Arguments = arguments is null ? [] : [.. arguments];
    }

    /// <summary>What kind of problem this is.</summary>
    public DiagnosticDescriptor Descriptor { get; }

    /// <summary>The effective severity.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>The English message.</summary>
    public string Message { get; }

    /// <summary>Where the problem was found.</summary>
    public DiagnosticLocation Location { get; }

    /// <summary>
    /// The element the problem is about, also one without an ID or with a duplicate ID; <see langword="null"/> for a
    /// problem with a file as a whole (including the root of an external file), or if not set when the diagnostic was
    /// created.
    /// </summary>
    /// <remarks>
    /// Every operation of this library that reports a problem with an element sets it; a summary of several elements
    /// names the first. It stays the same object after the model is changed: an element removed since, or one inside it,
    /// no longer leads up to <c>set.TaskData</c> (or <c>set.LinkList</c> for elements of the link list) through
    /// <see cref="IsoElement.Parent"/>. For a diagnostic about an unknown child element (ISOX1004), it is the element
    /// that holds the unknown one. A diagnostic keeps its element, and with it the whole model, in memory.
    /// </remarks>
    public IsoElement? Element { get; init; }

    /// <summary>
    /// The values <see cref="Message"/> was formatted from, in the order of the placeholders of the descriptor's
    /// <see cref="DiagnosticDescriptor.MessageFormat"/> (<c>{0}</c>, <c>{1}</c>, …), as each descriptor documents them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// To word a diagnostic differently, e.g. in another language, format a text of your own for its
    /// <see cref="Code"/> with these values, as <see cref="string.Format(System.IFormatProvider, string, object[])"/>
    /// does. The values are data: numbers, file names, element and attribute codes, IDs and versions, and enum values
    /// for the outcomes and reasons the message states in words: <see cref="FileOutcome"/>,
    /// <see cref="GridZoneProblem"/>, <see cref="ConversionRefusal"/>, <see cref="TimeLogHeaderIssue"/>,
    /// <see cref="ChildCountLimit"/>, <see cref="MissingFileRemedy"/> and <see cref="Model.PointFileFields"/>. Each
    /// documents the English words of its values.
    /// </para>
    /// <para>
    /// Some values are text: the element or attribute a message is about (e.g. <c>IsoTask.Status (TSK.G) of TSK1</c>),
    /// which is mostly codes and IDs; and reasons the system gives, such as the message of a file error, in its own
    /// language. <see cref="Location"/> holds the element's path and ID.
    /// </para>
    /// <para>
    /// Types: numbers are boxed integers of the type that holds them (<see cref="int"/>, <see cref="long"/>,
    /// <see cref="uint"/> or <see cref="byte"/>; versions are <see cref="int"/>), or <see cref="double"/> for computed
    /// areas and percentages (ISOX3004, ISOX3005), so format them without relying on one type; codes, IDs, names,
    /// paths and text are <see cref="string"/>; an argument that does not apply is
    /// <see langword="null"/>. Each descriptor has the same number of arguments in every diagnostic, the number its
    /// remarks list.
    /// </para>
    /// </remarks>
    public IReadOnlyList<object?> Arguments { get; }

    /// <summary>The stable ID of the descriptor, e.g. <c>ISOX2001</c>.</summary>
    public string Code => Descriptor.Id;

    /// <summary>
    /// Creates a diagnostic with the descriptor's default severity, its message formatted from
    /// <paramref name="messageArgs"/>, which become its <see cref="Arguments"/>.
    /// </summary>
    public static Diagnostic Create(DiagnosticDescriptor descriptor, DiagnosticLocation location, params object?[] messageArgs) =>
        Create(descriptor, null, location, messageArgs);

    /// <summary>Creates a diagnostic about <paramref name="element"/>, as <see cref="Create(DiagnosticDescriptor, DiagnosticLocation, object?[])"/> does.</summary>
    internal static Diagnostic Create(DiagnosticDescriptor descriptor, IsoElement? element, DiagnosticLocation location, params object?[] messageArgs)
    {
        Guard.NotNull(descriptor);
        Guard.NotNull(messageArgs);
        var message = string.Format(CultureInfo.InvariantCulture, descriptor.MessageFormat, DiagnosticPhrases.InWords(messageArgs));
        return new Diagnostic(descriptor, descriptor.DefaultSeverity, message, location, messageArgs) { Element = element };
    }

    /// <summary>Formats the diagnostic like a compiler message.</summary>
    public override string ToString()
    {
        var location = Location.ToString();
        var severity = Severity switch
        {
            DiagnosticSeverity.Error => "error",
            DiagnosticSeverity.Warning => "warning",
            _ => "info",
        };
        return (location.Length > 0 ? location + ": " : string.Empty) + severity + " " + Code + ": " + Message;
    }
}
