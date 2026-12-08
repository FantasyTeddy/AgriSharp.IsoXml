using System;
using System.Collections.Generic;
using System.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml;

/// <summary>The common part of all operation results: the diagnostics the operation reported.</summary>
public abstract class IsoXmlResult
{
    private protected IsoXmlResult(IReadOnlyList<Diagnostic> diagnostics)
    {
        Guard.NotNull(diagnostics);
        Diagnostics = diagnostics;
    }

    /// <summary>All diagnostics, in the order they were reported.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; private set; }

    /// <summary>Whether any diagnostic has severity <see cref="DiagnosticSeverity.Error"/>.</summary>
    public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>Replaces the diagnostics with a new list, e.g. one with more diagnostics; the old list stays as it is.</summary>
    private protected void ReplaceDiagnostics(IReadOnlyList<Diagnostic> diagnostics) => Diagnostics = diagnostics;

    private protected void ThrowIfErrorsCore(string operation)
    {
        if (HasErrors)
        {
            throw new IsoXmlDiagnosticsException(operation + " reported errors.", Diagnostics);
        }
    }
}

/// <summary>The result of loading a task data set.</summary>
public sealed class LoadResult : IsoXmlResult
{
    internal LoadResult(TaskDataSet taskDataSet, IReadOnlyList<Diagnostic> diagnostics)
        : base(diagnostics)
    {
        TaskDataSet = taskDataSet;
    }

    /// <summary>The loaded task data set.</summary>
    public TaskDataSet TaskDataSet { get; }

    /// <summary>Throws an <see cref="IsoXmlDiagnosticsException"/> if loading reported errors; otherwise returns this result.</summary>
    public LoadResult ThrowIfErrors()
    {
        ThrowIfErrorsCore("Loading the task data set");
        return this;
    }
}

/// <summary>The result of saving a task data set.</summary>
public sealed class SaveResult : IsoXmlResult
{
    internal SaveResult(IReadOnlyList<Diagnostic> diagnostics)
        : base(diagnostics)
    {
    }

    /// <summary>Throws an <see cref="IsoXmlDiagnosticsException"/> if saving reported errors; otherwise returns this result.</summary>
    public SaveResult ThrowIfErrors()
    {
        ThrowIfErrorsCore("Saving the task data set");
        return this;
    }
}

/// <summary>
/// The result of converting a task data set with <c>TaskDataSet.ConvertAsync</c>: what changed, or with errors, why
/// nothing did. With errors, the other diagnostics describe what the conversion would change once the errors are
/// resolved; nothing of it has changed. From <c>TaskDataSet.PreviewConversionAsync</c>, the same diagnostics describe
/// what converting would change; nothing has changed.
/// </summary>
public sealed class ConversionResult : IsoXmlResult
{
    internal ConversionResult(IReadOnlyList<Diagnostic> diagnostics)
        : base(diagnostics)
    {
    }

    /// <summary>
    /// Throws an <see cref="IsoXmlDiagnosticsException"/> if the conversion was refused (it reported errors, and nothing
    /// changed); otherwise returns this result.
    /// </summary>
    public ConversionResult ThrowIfErrors()
    {
        ThrowIfErrorsCore("Converting the task data set");
        return this;
    }
}

/// <summary>The result of checking a task data set with <c>TaskDataSet.ValidateAsync</c>.</summary>
public sealed class ValidationResult : IsoXmlResult
{
    internal ValidationResult(IReadOnlyList<Diagnostic> diagnostics)
        : base(diagnostics)
    {
    }

    /// <summary>Throws an <see cref="IsoXmlDiagnosticsException"/> if the check reported errors; otherwise returns this result.</summary>
    public ValidationResult ThrowIfErrors()
    {
        ThrowIfErrorsCore("Validating the task data set");
        return this;
    }
}

/// <summary>
/// Thrown by <c>ThrowIfErrors()</c>, and by operations in strict mode, when diagnostics with severity
/// <see cref="DiagnosticSeverity.Error"/> were reported.
/// </summary>
public sealed class IsoXmlDiagnosticsException : IsoXmlException
{
    /// <summary>Creates the exception.</summary>
    public IsoXmlDiagnosticsException()
        : this("The operation reported errors.", [])
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public IsoXmlDiagnosticsException(string message)
        : this(message, [])
    {
    }

    /// <summary>Creates the exception with a message and an inner exception.</summary>
    public IsoXmlDiagnosticsException(string message, Exception innerException)
        : base(message, innerException)
    {
        Diagnostics = [];
    }

    /// <summary>Creates the exception with a message and the diagnostics of the operation.</summary>
    public IsoXmlDiagnosticsException(string message, IReadOnlyList<Diagnostic> diagnostics)
        : base(BuildMessage(message, diagnostics))
    {
        Diagnostics = diagnostics;
    }

    /// <summary>All diagnostics of the operation, including warnings and information.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; private set; }

    private static string BuildMessage(string message, IReadOnlyList<Diagnostic>? diagnostics)
    {
        var first = diagnostics?.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        return first is null ? message : message + " First error: " + first;
    }
}
