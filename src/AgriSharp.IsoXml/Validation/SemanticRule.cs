using System;
using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Validation;

/// <summary>
/// A rule about the meaning of the task data that its schema cannot express. Each rule reports its own diagnostics, has
/// its own tests, and names its source in its documentation.
/// </summary>
/// <remarks>
/// Rules run synchronously and read no file content, only what the model and the set's file list say; a rule that needs
/// content (cells, TimeLog records) needs a decision on how validation reads it first.
/// </remarks>
internal interface ISemanticRule
{
    /// <summary>Checks the task data and reports what is wrong with it; never changes the set.</summary>
    void Check(SemanticContext context);
}

/// <summary>
/// What a semantic rule sees of the set, and where it reports. Rules report only through <see cref="Report"/>, so that
/// every diagnostic passes one place, and they do not see what other checks reported.
/// </summary>
internal sealed class SemanticContext
{
    private readonly Func<string, TaskDataSetFile?> _findFile;
    private readonly string _taskDataPath;
    private readonly IElementPlacement _placement;
    private readonly List<Diagnostic> _diagnostics;

    /// <param name="taskData">The task data, with the elements of its external files.</param>
    /// <param name="options">The options of the validation.</param>
    /// <param name="findFile">Finds a file of the set by the name a reference gives, ignoring case.</param>
    /// <param name="taskDataPath">The path of <c>TASKDATA.XML</c>.</param>
    /// <param name="placement">Where top-level elements are placed, so that locations name their external file.</param>
    /// <param name="diagnostics">Where the rules report.</param>
    public SemanticContext(
        IsoTaskData taskData,
        ValidationOptions options,
        Func<string, TaskDataSetFile?> findFile,
        string taskDataPath,
        IElementPlacement placement,
        List<Diagnostic> diagnostics)
    {
        TaskData = taskData;
        Options = options;
        _findFile = findFile;
        _taskDataPath = taskDataPath;
        _placement = placement;
        _diagnostics = diagnostics;
    }

    /// <summary>The task data, with the elements of its external files.</summary>
    public IsoTaskData TaskData { get; }

    /// <summary>The options of the validation.</summary>
    public ValidationOptions Options { get; }

    /// <summary>
    /// A file of the set by the name a reference gives, ignoring case, or <see langword="null"/> if the set does not
    /// contain it. The file may be unavailable, and its length may be unknown.
    /// </summary>
    public TaskDataSetFile? FindFile(string name) => _findFile(name);

    /// <summary>Reports a diagnostic at an element, in the file that holds it.</summary>
    public void Report(DiagnosticDescriptor descriptor, IsoElement element, params object?[] messageArgs) =>
        _diagnostics.Add(Diagnostic.Create(descriptor, ElementLocation.For(element, _taskDataPath, _placement), messageArgs));
}

/// <summary>The semantic rules, in the order <see cref="TaskDataSet.Validate"/> runs them.</summary>
internal static class SemanticRules
{
    public static IReadOnlyList<ISemanticRule> All { get; } = [new GridLayoutRule()];

    /// <summary>Runs every rule.</summary>
    public static void Check(SemanticContext context)
    {
        foreach (var rule in All)
        {
            rule.Check(context);
        }
    }
}
