using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Validation;

/// <summary>
/// A rule about the meaning of the task data that its schema cannot express. Each rule reports its own diagnostics, has
/// its own tests, and names its source in its documentation.
/// </summary>
/// <remarks>
/// Rules read the file content they need through <see cref="SemanticContext"/> (the points of binary point files); a
/// rule that needs other content (cells, TimeLog records) needs a decision on how validation reads it first.
/// </remarks>
internal interface ISemanticRule
{
    /// <summary>Checks the task data and reports what is wrong with it; never changes the set.</summary>
    Task CheckAsync(SemanticContext context, CancellationToken cancellationToken);
}

/// <summary>
/// What a semantic rule sees of the set, and where it reports. Rules report only through <see cref="Report"/>, so that
/// every diagnostic passes one place, and they do not see what other checks reported.
/// </summary>
internal sealed class SemanticContext
{
    private readonly Func<string, TaskDataSetFile?> _findFile;
    private readonly Func<IsoList<IsoPoint>, CancellationToken, PointValidation, Task<PointList>> _readPoints;
    private readonly string _taskDataPath;
    private readonly IElementPlacement _placement;
    private readonly List<Diagnostic> _diagnostics;

    /// <param name="taskData">The task data, with the elements of its external files.</param>
    /// <param name="options">The options of the validation.</param>
    /// <param name="findFile">Finds a file of the set by the name a reference gives, ignoring case.</param>
    /// <param name="fileReferences">Each element of the task data that names a file, with the name.</param>
    /// <param name="readPoints">Reads the points of a list as validation reads them, those of binary point files included.</param>
    /// <param name="taskDataPath">The path of <c>TASKDATA.XML</c>.</param>
    /// <param name="placement">Where top-level elements are placed, so that locations name their external file.</param>
    /// <param name="diagnostics">Where the rules report.</param>
    public SemanticContext(
        IsoTaskData taskData,
        ValidationOptions options,
        Func<string, TaskDataSetFile?> findFile,
        IReadOnlyList<(IsoElement Element, string FileName)> fileReferences,
        Func<IsoList<IsoPoint>, CancellationToken, PointValidation, Task<PointList>> readPoints,
        string taskDataPath,
        IElementPlacement placement,
        List<Diagnostic> diagnostics)
    {
        TaskData = taskData;
        Options = options;
        _findFile = findFile;
        FileReferences = fileReferences;
        _readPoints = readPoints;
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

    /// <summary>Each element of the task data that names a file, with the name it gives, in model order.</summary>
    public IReadOnlyList<(IsoElement Element, string FileName)> FileReferences { get; }

    /// <summary>
    /// Reads the points of a list, those of binary point files included, and reports what reading finds: a point file
    /// that ends within a point (ISOX5028), holds values out of range (ISOX5029) or cannot be read (ISOX5031), and a point
    /// whose file layout is unknown (ISOX1008). A point file the set lacks or cannot use is left to the diagnostics about
    /// the set's files, and a point without a position to those about its structure.
    /// </summary>
    /// <returns>The points that could be read, and whether they are all of the list's positions.</returns>
    public async Task<(PointList Points, bool Complete)> ReadPointsAsync(IsoList<IsoPoint> points, CancellationToken cancellationToken)
    {
        var validation = new PointValidation(Locate);
        var read = await _readPoints(points, cancellationToken, validation).ConfigureAwait(false);
        _diagnostics.AddRange(read.Diagnostics);
        return (read, validation.Complete);
    }

    /// <summary>Reports a diagnostic at an element, in the file that holds it.</summary>
    public void Report(DiagnosticDescriptor descriptor, IsoElement element, params object?[] messageArgs) =>
        _diagnostics.Add(Diagnostic.Create(descriptor, element, Locate(element), messageArgs));

    /// <summary>Where an element is, in the file that holds it.</summary>
    private DiagnosticLocation Locate(IsoElement element) => ElementLocation.For(element, _taskDataPath, _placement);
}

/// <summary>The semantic rules, in the order <see cref="TaskDataSet.ValidateAsync"/> runs them.</summary>
internal static class SemanticRules
{
    public static IReadOnlyList<ISemanticRule> All { get; } = [new GridLayoutRule(), new PolygonAreaRule(), new PointFileRule()];

    /// <summary>Runs every rule.</summary>
    public static async Task CheckAsync(SemanticContext context, CancellationToken cancellationToken)
    {
        foreach (var rule in All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await rule.CheckAsync(context, cancellationToken).ConfigureAwait(false);
        }
    }
}
