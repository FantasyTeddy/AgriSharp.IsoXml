using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Validation;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// Checks the set without saving or changing it: what a save would report about its structure and references, what
    /// is wrong with the set's files, and whether the task data follows rules about its meaning that its schema cannot
    /// express.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The structure is checked against the schema of the set's version (<see cref="IsoTaskData.VersionMajor"/>): ranges,
    /// lengths, patterns, child counts, required attributes, enumeration values and what the version defines. References
    /// are checked as a save writes them: unresolved, to another element type, to an element outside the set, and IDs
    /// used twice or spelled differently; so are the links by object ID within each device (ISOX2007 to ISOX2010). The
    /// check is that of a save that writes each external file on its own and keeps the files that are missing or cannot
    /// be read, as a save back to the set's source does; merging external files, or saving a single XML file, places the
    /// same problems in <c>TASKDATA.XML</c>.
    /// </para>
    /// <para>
    /// The set's files are reported as loading reports them: external files and a link list that are missing or cannot
    /// be read, files that are not available, files that references name but the set does not contain, stated file
    /// lengths that differ from the files, and text that was replaced while decoding. What a save does with them depends
    /// on where it saves, so saving reports that. The lengths of files in a folder are taken from the folder. Only here,
    /// not when loading or saving, a file named as a grid's, a TimeLog's or a point file's that no element names is
    /// reported (<see cref="IsoXmlDiagnostics.FileNotNamed"/>).
    /// </para>
    /// <para>
    /// Stated file lengths are checked as they are stated; a save first sets them to the actual lengths (see
    /// <see cref="IsoXmlDiagnostics.FileLengthMismatch"/>), so a stated length outside the schema's range is reported here
    /// but not by the save. The problems loading reported for the set's files are reported again. Do not change the set
    /// while it is being validated (see <see cref="TaskDataSet"/> on thread safety).
    /// </para>
    /// <para>
    /// The rules about meaning are checked only here, not when loading or saving. Each grid is checked against its
    /// layout from the length of its file, without reading its cells (<see cref="IsoXmlDiagnostics.GridFileSizeMismatch"/>,
    /// <see cref="IsoXmlDiagnostics.GridZoneUnusable"/>, and <see cref="IsoXmlDiagnostics.DuplicateTreatmentZoneCode"/>
    /// for the zones of tasks with grids, the one reference diagnostic a save does not report). Grids that lack their
    /// type, rows or columns, and grid files that are missing, unavailable or of unknown length, are left to the
    /// diagnostics about those; a grid that passes can still be too large for <see cref="ReadGridCellsAsync"/> to read
    /// into memory.
    /// </para>
    /// <para>
    /// The rings of every polygon are read, with the points of binary point files, to check that each has at least
    /// three different positions (<see cref="IsoXmlDiagnostics.RingTooFewPositions"/>) and that the areas partfields
    /// and polygons state agree with them (<see cref="IsoXmlDiagnostics.StatedAreaDiffers"/>, <see
    /// cref="IsoXmlDiagnostics.StatedAreaZero"/>). The binary point files of other line strings, such as guidance lines
    /// and tram lines, and of partfields' own points are read too. What reading the point files finds is reported as
    /// reading them reports it (e.g. <see cref="IsoXmlDiagnostics.PointFileTruncated"/>); a point file that cannot be
    /// read from storage or is damaged is reported (<see cref="IsoXmlDiagnostics.PointFileNotRead"/>), and validation
    /// continues. The header of every binary TimeLog is read, even without its binary file, and what <see
    /// cref="OpenTimeLogAsync"/> would find in it is reported (<see
    /// cref="IsoXmlDiagnostics.TimeLogHeaderValueIgnored"/>, <see
    /// cref="IsoXmlDiagnostics.InvalidTimeLogValueDefinition"/>), as is a header it would refuse (<see
    /// cref="IsoXmlDiagnostics.TimeLogHeaderNotRead"/>). No other file content is read: neither grid cells nor TimeLog
    /// records, so <see cref="IsoXmlDiagnostics.TimeLogHeaderNotFollowed"/> is not reported.
    /// </para>
    /// </remarks>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The diagnostics, in the order a save reports them, followed by those about files no element names, those about
    /// TimeLog headers and those of the rules about meaning; nothing is changed.
    /// </returns>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    /// <seealso cref="ValidationOptions"/>
    public async Task<ValidationResult> ValidateAsync(ValidationOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        options ??= ValidationOptions.Default;
        var diagnostics = new List<Diagnostic>();
        var snapshot = _placement.Snapshot(TaskDataFolder);

        // The XML files are checked as a save writes them, with their external files apart. As in a save over the set's
        // source, a missing or unreadable file is kept with its reference.
        var generated = _placement.Files.Where(f => f.IsReadable && snapshot.IsWritten(f, dropUnknown: false)).ToList();
        bool WritesReference(IsoExternalFileReference reference) =>
            _placement.FileOfReference(reference) is not { } file || file.IsMissing || !file.IsReadable || generated.Contains(file);

        diagnostics.AddRange(TaskDataXml.Check(
            TaskData,
            new XmlWriteOptions(
                options.Normalize,
                DropUnknownContent: false,
                FilePath: TaskDataPath,
                Placement: snapshot,
                TopLevelSequence: TaskDataChildren(snapshot, WritesReference, merge: false, options.Normalize))));
        ReportReferenceNames(diagnostics, TaskDataPath, WritesReference);
        foreach (var file in generated)
        {
            diagnostics.AddRange(TaskDataXml.Check(
                file.Contents,
                new XmlWriteOptions(options.Normalize, DropUnknownContent: false, ExternalFileVersion, TaskDataFolder + file.FileName, snapshot.ElementsOf(file), snapshot)));
        }

        ReportExternalFileState(diagnostics);

        var linkListPath = TaskDataFolder + LinkListPath();
        if (_linkListUnreadable is { } unreadable)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.LinkListUnreadable, new DiagnosticLocation(linkListPath), LinkListPath(), unreadable.TrimEnd('.'), FileOutcome.Kept));
        }
        else if (_linkList is not null)
        {
            diagnostics.AddRange(TaskDataXml.Check(
                _linkList, new XmlWriteOptions(options.Normalize, DropUnknownContent: false, IsoVersion.V4, linkListPath)));
        }

        ModelReferences.Check(
            TaskData,
            diagnostics,
            TaskDataPath,
            snapshot,
            _linkList is null ? null : (_linkList, linkListPath),
            preserve: !options.Normalize);

        ReportMissingFiles(diagnostics, TaskDataPath, snapshot);
        ReportLengthMismatches(diagnostics, TaskDataPath, snapshot);
        diagnostics.AddRange(_replacedText);
        foreach (var file in _files.Where(f => !f.IsAvailable))
        {
            diagnostics.Add(UnavailableFileDiagnostic(file));
        }

        ReportFilesNotNamed(diagnostics);
        await ReportTimeLogHeadersAsync(diagnostics, cancellationToken).ConfigureAwait(false);

        await SemanticRules.CheckAsync(
            new SemanticContext(
                TaskData,
                options,
                name => FindReferencedFile(name) is { } file ? Describe(file) : null,
                [.. FileReferencesOf(TaskData).Select(r => (r.Element, r.FileName))],
                (points, token, validation) => ReadPointsCoreAsync(points, token, validation),
                TaskDataPath,
                snapshot,
                diagnostics),
            cancellationToken).ConfigureAwait(false);

        return new ValidationResult(diagnostics);
    }

    /// <summary>Reports the external files that are missing or cannot be read, in the words of loading.</summary>
    private void ReportExternalFileState(List<Diagnostic> diagnostics)
    {
        foreach (var file in _placement.Files)
        {
            if (file.IsMissing)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.ExternalFileMissing, file.References[0], ElementLocation.For(file.References[0], TaskDataPath), file.FileName, FileOutcome.Kept));
            }
            else if (file.UnreadableReason is { } reason)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.ExternalFileUnreadable, FileLocation(file.FileName), file.FileName, reason.TrimEnd('.'), FileOutcome.Kept));
            }
        }
    }
}
