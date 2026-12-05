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
    public Diagnostic(DiagnosticDescriptor descriptor, DiagnosticSeverity severity, string message, DiagnosticLocation location)
    {
        Guard.NotNull(descriptor);
        Guard.NotNull(message);
        Guard.NotNull(location);
        Descriptor = descriptor;
        Severity = severity;
        Message = message;
        Location = location;
    }

    /// <summary>What kind of problem this is.</summary>
    public DiagnosticDescriptor Descriptor { get; }

    /// <summary>The effective severity.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>The English message.</summary>
    public string Message { get; }

    /// <summary>Where the problem was found.</summary>
    public DiagnosticLocation Location { get; }

    /// <summary>The stable ID of the descriptor, e.g. <c>ISOX2001</c>.</summary>
    public string Code => Descriptor.Id;

    /// <summary>Creates a diagnostic with the descriptor's default severity and a formatted message.</summary>
    public static Diagnostic Create(DiagnosticDescriptor descriptor, DiagnosticLocation location, params object?[] messageArgs)
    {
        Guard.NotNull(descriptor);
        var message = string.Format(CultureInfo.InvariantCulture, descriptor.MessageFormat, messageArgs);
        return new Diagnostic(descriptor, descriptor.DefaultSeverity, message, location);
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
