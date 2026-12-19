using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>
    /// Saves the set as a zip file if <paramref name="path"/> ends with <c>.zip</c>, as a single XML file if it ends
    /// with <c>.xml</c>, and otherwise as a folder, the one that contains <c>TASKDATA.XML</c>. The zip file the set was
    /// loaded from is saved as a zip whatever its extension.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A folder save replaces the task data set in the folder, not the folder. A new or empty folder simply receives
    /// the files. A folder with content is only used if it contains a <c>TASKDATA.XML</c>, and needs
    /// <see cref="SaveOptions.Overwrite"/>; then the new files replace the old ones, ISOXML files (short names ending in
    /// <c>.XML</c> or <c>.BIN</c>) that the new set does not contain are removed, and any other files and subfolders are
    /// left alone. A zip file or XML file that exists is replaced as a whole, and needs <see cref="SaveOptions.Overwrite"/>
    /// too.
    /// </para>
    /// <para>
    /// Files are written under temporary names first, so a save that fails leaves the target as it was; only if the
    /// final renames into a folder fail halfway can some new files stand next to the previous <c>TASKDATA.XML</c>, which
    /// is renamed last.
    /// </para>
    /// <para>
    /// Saving to the folder (or its <c>TASKDATA.XML</c>) or zip file the set was loaded from updates it, without
    /// <see cref="SaveOptions.Overwrite"/>, and keeps every file that is not part of the set. A folder gets only what
    /// changed: <c>TASKDATA.XML</c>, the files added or replaced through <see cref="Files"/>, and files of the set that
    /// are missing there; files removed through <see cref="Files"/> are deleted. A zip file is rewritten without the
    /// removed files, and every entry that is not part of the set is kept unchanged (by name: of several entries with
    /// the same name only the first is kept, and empty folder entries are dropped).
    /// </para>
    /// <para>
    /// A single XML file holds the elements of external files, merged in, but no other files of the set, such as binary
    /// log data; each save that leaves files out reports <see cref="IsoXmlDiagnostics.FilesNotSavedWithXml"/>, an error,
    /// so <see cref="SaveOptions.Strict"/> refuses it.
    /// </para>
    /// </remarks>
    /// <exception cref="IOException">
    /// The target exists, is not the set's own source and <see cref="SaveOptions.Overwrite"/> is not set; or it is a non-empty folder that holds no
    /// <c>TASKDATA.XML</c>, or a folder where a file is expected (or the reverse); or a file could not be read or written.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">A file or folder may not be read or written.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that has been closed since.</exception>
    /// <exception cref="IsoXmlFormatException">A file of the set is damaged; nothing was written. Loading with <see cref="LoadOptions.Detach"/> leaves such files out, but saving back to the own zip file keeps every entry that is not part of the set, so a damaged one fails the save there.</exception>
    /// <exception cref="IsoXmlLimitExceededException">Reading the set's files exceeds <see cref="LoadOptions.MaxSetSize"/>; nothing was written. Loading with <see cref="LoadOptions.Detach"/> leaves such files out.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Saving reported errors and <see cref="SaveOptions.Strict"/> is set; nothing was written.</exception>
    public async Task<SaveResult> SaveAsync(string path, SaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(path);
        options ??= SaveOptions.Default;
        var fullPath = StoragePaths.Canonical(path);
        // The own zip is written as a zip whatever its extension; only the zip itself needs no Overwrite.
        var ownZip = IsOwnZip(fullPath);
        var asZip = ownZip
            || fullPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || (_origin is ZipTaskDataSource && string.Equals(fullPath, _originLocation, StringComparison.OrdinalIgnoreCase));
        if (!asZip && fullPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            return await SaveXmlFileAsync(fullPath, options, cancellationToken).ConfigureAwait(false);
        }

        var route = OwnSourceRoute(asZip ? null : fullPath, asZip ? fullPath : null)
            ?? new WriteRoute(
                asZip ? new ZipTaskDataTarget(fullPath, options.Overwrite || ownZip) : new DirectoryTaskDataTarget(fullPath, options.Overwrite),
                OverOrigin: false,
                OwnsTarget: true);
        return await SaveToAsync(route, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves the set back to where it was loaded from, updating it in place: the folder that holds its
    /// <c>TASKDATA.XML</c> (whatever path was passed to <see cref="LoadAsync(string, LoadOptions?, CancellationToken)"/>),
    /// the XML file, the zip file, a source that can be updated (<see cref="IUpdatableTaskDataSource"/>, such as a
    /// <see cref="MemoryTaskDataStore"/>), or a source that is also a target. No <see cref="SaveOptions.Overwrite"/> is needed.
    /// </summary>
    /// <remarks>
    /// The update follows the rules of <see cref="SaveAsync(string, SaveOptions?, CancellationToken)"/> for the set's
    /// own source: every file that is not part of the set is kept. A source that can be updated gets only what changed,
    /// as a folder does, and files removed through <see cref="Files"/> are deleted there; a source that is a target is
    /// rewritten as a whole, as a zip file is.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The set was created in code, loaded from a stream (use <see cref="SaveZipAsync"/> or <see cref="SaveXmlAsync"/>),
    /// or loaded from a source that cannot be written to.
    /// </exception>
    /// <exception cref="IOException">A file could not be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file or folder may not be read or written.</exception>
    /// <exception cref="IsoXmlFormatException">A file of the set is damaged; nothing was written. Loading with <see cref="LoadOptions.Detach"/> leaves such files out, but saving back to the own zip file keeps every entry that is not part of the set, so a damaged one fails the save there.</exception>
    /// <exception cref="IsoXmlLimitExceededException">Reading the set's files exceeds <see cref="LoadOptions.MaxSetSize"/>; nothing was written. Loading with <see cref="LoadOptions.Detach"/> leaves such files out.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Saving reported errors and <see cref="SaveOptions.Strict"/> is set; nothing was written.</exception>
    public Task<SaveResult> SaveAsync(SaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (_origin is null)
        {
            throw new InvalidOperationException("The set was created in code, so there is nowhere to save it back to. Pass a path, stream or target.");
        }

        if (_loadedFromStream)
        {
            throw new InvalidOperationException(
                "The set was loaded from a stream, which is not written back implicitly. Use SaveZipAsync or SaveXmlAsync with the stream.");
        }

        return _origin switch
        {
            IUpdatableTaskDataSource updatable => SaveToAsync(new UpdateRoute(updatable), options ?? SaveOptions.Default, cancellationToken),
            ZipTaskDataSource { FilePath: { } zip } => SaveAsync(zip, options, cancellationToken),
            ITaskDataTarget target => SaveAsync(target, options, cancellationToken),
            _ => throw new InvalidOperationException(
                "The set was loaded from a source that cannot be written to. Pass a path, stream or target."),
        };
    }

    /// <summary>
    /// Saves the set as a zip archive into <paramref name="stream"/> at its current position; the stream stays open.
    /// The archive is written directly: if saving fails, the stream holds incomplete content and should be discarded.
    /// A seekable stream is cut off after the archive, so that older, longer content does not remain behind it.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is the stream the set was loaded from.</exception>
    /// <exception cref="IOException">The stream or a file of the set could not be read or written.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that has been closed since.</exception>
    /// <exception cref="IsoXmlFormatException">A file of the set is damaged. Loading with <see cref="LoadOptions.Detach"/> leaves such files out.</exception>
    /// <exception cref="IsoXmlLimitExceededException">Reading the set's files exceeds <see cref="LoadOptions.MaxSetSize"/>. Loading with <see cref="LoadOptions.Detach"/> leaves such files out.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Saving reported errors and <see cref="SaveOptions.Strict"/> is set; nothing was written.</exception>
    public async Task<SaveResult> SaveZipAsync(Stream stream, SaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        ThrowIfSourceStream(stream, nameof(stream));
        var (plan, diagnostics) = PrepareSave(options ?? SaveOptions.Default, xmlOnly: false, keepsUnavailable: false);
        var target = new ZipTaskDataTarget(stream);
        try
        {
            await WriteFilesAsync(target, plan, overOrigin: false, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await target.DisposeAsync().ConfigureAwait(false);
        }

        return new SaveResult(diagnostics);
    }

    /// <summary>
    /// Saves only <c>TASKDATA.XML</c> into <paramref name="stream"/> at its current position; the stream stays open.
    /// A seekable stream is cut off after the XML, so that older, longer content does not remain behind it.
    /// </summary>
    /// <remarks>
    /// The elements of external files are merged in. The set's other files, such as binary log data, are not written;
    /// each save that leaves files out reports
    /// <see cref="IsoXmlDiagnostics.FilesNotSavedWithXml"/>, an error, so <see cref="SaveOptions.Strict"/> refuses it.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is the stream the set reads its other files from.</exception>
    /// <exception cref="IOException">The stream could not be written.</exception>
    /// <exception cref="NotSupportedException">The stream is not writable.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Saving reported errors and <see cref="SaveOptions.Strict"/> is set; nothing was written.</exception>
    public async Task<SaveResult> SaveXmlAsync(Stream stream, SaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        ThrowIfSourceStream(stream, nameof(stream));
        var (plan, diagnostics) = PrepareSave(options ?? SaveOptions.Default, xmlOnly: true, keepsUnavailable: false);
        using (plan)
        {
            await stream.WriteChunkAsync(plan.TaskData.GetBuffer(), 0, (int)plan.TaskData.Length, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            if (stream.CanSeek)
            {
                stream.SetLength(stream.Position);
            }
        }

        return new SaveResult(diagnostics);
    }

    /// <summary>Saves the set into any target and commits it. The caller disposes the target.</summary>
    /// <remarks>
    /// <see cref="SaveOptions.Overwrite"/> does not apply; the built-in targets take their own <c>overwrite</c> parameter.
    /// A built-in target that writes to the set's own source (the same folder, zip file or
    /// <see cref="MemoryTaskDataStore"/>) updates it as <see cref="SaveAsync(string, SaveOptions?, CancellationToken)"/>
    /// does, whatever its <c>overwrite</c> parameter, and so does any object that is both the source the set was loaded
    /// from and the target: through <see cref="IUpdatableTaskDataSource.BeginUpdateAsync"/> if it can be updated. Other
    /// targets cannot be recognised: a custom target must not write over the set's own source.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="target"/> writes into the stream the set reads its files from.</exception>
    /// <exception cref="IOException">A file could not be read or written, or the target may not be replaced.</exception>
    /// <exception cref="UnauthorizedAccessException">A file or folder may not be read or written.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that has been closed since.</exception>
    /// <exception cref="IsoXmlFormatException">A file of the set is damaged. Loading with <see cref="LoadOptions.Detach"/> leaves such files out.</exception>
    /// <exception cref="IsoXmlLimitExceededException">Reading the set's files exceeds <see cref="LoadOptions.MaxSetSize"/>. Loading with <see cref="LoadOptions.Detach"/> leaves such files out.</exception>
    /// <exception cref="IsoXmlDiagnosticsException">Saving reported errors and <see cref="SaveOptions.Strict"/> is set; nothing was written.</exception>
    public async Task<SaveResult> SaveAsync(ITaskDataTarget target, SaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(target);
        if (target is ZipTaskDataTarget { CallerStream: { } stream })
        {
            ThrowIfSourceStream(stream, nameof(target));
        }

        // The own source is written through an update or a fresh target, which may replace it; the caller's target
        // keeps its own rules and is never started.
        var ownSource = target switch
        {
            DirectoryTaskDataTarget folder => OwnSourceRoute(folder.TargetPath, null),
            ZipTaskDataTarget { FilePath: { } zip } => OwnSourceRoute(null, zip),
            _ => null,
        };
        var route = ownSource
            ?? (!ReferenceEquals(target, _origin) ? new WriteRoute(target, OverOrigin: false, OwnsTarget: false)
                : _origin is IUpdatableTaskDataSource updatable ? new UpdateRoute(updatable)
                : new WriteRoute(target, OverOrigin: true, OwnsTarget: false));
        return await SaveToAsync(route, options ?? SaveOptions.Default, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Where a save goes: an update of the own source, or a target that receives the whole set.</summary>
    private abstract record SaveRoute;

    /// <summary>The own source, updated in place.</summary>
    private sealed record UpdateRoute(IUpdatableTaskDataSource Origin) : SaveRoute;

    /// <summary>A target that receives the whole set.</summary>
    /// <param name="Target">The target.</param>
    /// <param name="OverOrigin">Whether the target replaces the own source, keeping every entry that is not part of the set.</param>
    /// <param name="OwnsTarget">Whether the save created the target and disposes it.</param>
    private sealed record WriteRoute(ITaskDataTarget Target, bool OverOrigin, bool OwnsTarget) : SaveRoute;

    /// <summary>
    /// The route to the set's own source if a folder or zip path is it: its folder is updated, its zip file rewritten.
    /// </summary>
    /// <exception cref="IOException">The folder is the one passed to load, above the set's own folder.</exception>
    private SaveRoute? OwnSourceRoute(string? folderPath, string? zipPath)
    {
        if (folderPath is not null)
        {
            if (OwnFolderSource(folderPath) is { } own)
            {
                return new UpdateRoute(own);
            }

            if (IsLoadFolderAboveTheSet(folderPath))
            {
                throw LoadFolderAboveTheSet(folderPath);
            }
        }

        // An own zip that was deleted since loading (possible for a detached set) has nothing to keep.
        return zipPath is not null && IsOwnZip(zipPath) && File.Exists(zipPath)
            ? new WriteRoute(new ZipTaskDataTarget(zipPath, overwrite: true), OverOrigin: true, OwnsTarget: true)
            : null;
    }

    /// <summary>Saves the set along a route: prepares TASKDATA.XML, writes, and records a save to the own source.</summary>
    private async Task<SaveResult> SaveToAsync(SaveRoute route, SaveOptions options, CancellationToken cancellationToken)
    {
        var write = route as WriteRoute;
        try
        {
            var (plan, diagnostics) = PrepareSave(options, xmlOnly: false, keepsUnavailable: write is null or { OverOrigin: true });
            if (route is UpdateRoute update)
            {
                await UpdateAsync(update.Origin, plan, diagnostics, cancellationToken).ConfigureAwait(false);
            }
            else if (write is not null)
            {
                await WriteFilesAsync(write.Target, plan, write.OverOrigin, cancellationToken).ConfigureAwait(false);
                if (write.OverOrigin)
                {
                    MarkSavedToOrigin([], plan);
                }

                if (write.Target is DirectoryTaskDataTarget folder)
                {
                    AddNotRemoved(folder.NotRemoved, diagnostics);
                }
            }

            return new SaveResult(diagnostics);
        }
        catch when (write?.Target is MemoryTaskDataStore store)
        {
            // A store usually lives longer than one save; files of a failed save must not end up in its next commit.
            // An update of the store leaves its pending files alone, so they are not discarded then.
            store.DiscardPending();
            throw;
        }
        finally
        {
            if (write is { OwnsTarget: true })
            {
                await write.Target.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Reports the files that could not be removed from a folder.</summary>
    private static void AddNotRemoved(IReadOnlyList<(string Name, string Reason)> notRemoved, List<Diagnostic> diagnostics) =>
        diagnostics.AddRange(notRemoved.Select(f => Diagnostic.Create(
            IsoXmlDiagnostics.LeftoverFileNotRemoved, new DiagnosticLocation(f.Name), f.Name, f.Reason)));

    /// <summary>Writes only TASKDATA.XML to a file, through a temporary file next to it.</summary>
    private async Task<SaveResult> SaveXmlFileAsync(string fullPath, SaveOptions options, CancellationToken cancellationToken)
    {
        // The set's own TASKDATA.XML (in any case): the files of the set belong next to it, so this updates the own
        // folder, writing TASKDATA.XML under the name it has.
        var folder = Path.GetDirectoryName(fullPath)!;
        if (string.Equals(Path.GetFileName(fullPath), FileNameOf(_taskDataOriginPath ?? string.Empty), StringComparison.OrdinalIgnoreCase)
            && OriginFolderSource(folder) is { } ownFolder)
        {
            return await SaveToAsync(new UpdateRoute(ownFolder), options, cancellationToken).ConfigureAwait(false);
        }

        // A second TASKDATA.XML above the set would be loaded instead of it.
        if (IsTaskDataName(Path.GetFileName(fullPath)) && IsLoadFolderAboveTheSet(folder))
        {
            throw LoadFolderAboveTheSet(folder);
        }

        var (plan, diagnostics) = PrepareSave(options, xmlOnly: true, keepsUnavailable: false);
        using (plan)
        {
            var xml = plan.TaskData;
            if (Directory.Exists(fullPath))
            {
                throw new IOException($"'{fullPath}' is a folder, not a file.");
            }

            if (File.Exists(fullPath) && !options.Overwrite)
            {
                throw new IOException($"The file '{fullPath}' already exists. Set SaveOptions.Overwrite to replace it.");
            }

            _ = Directory.CreateDirectory(folder);
            xml.Position = 0;
            await ReplaceFileAsync(fullPath, xml, options.Overwrite, cancellationToken).ConfigureAwait(false);
        }

        return new SaveResult(diagnostics);
    }

    /// <summary>Refuses to write into the stream the set reads its other files from, which would destroy them.</summary>
    private void ThrowIfSourceStream(Stream stream, string paramName)
    {
        if (_source is ZipTaskDataSource { SourceStream: { } sourceStream } && ReferenceEquals(sourceStream, stream))
        {
            throw new ArgumentException(
                "The set cannot be saved into the stream it was loaded from, because its other files are still read from that stream. "
                + "Save into another stream, or load with LoadOptions.Detach = true and set the stream's Position (e.g. to 0) before saving.",
                paramName);
        }
    }

    /// <summary>
    /// The source of the set's own folder if <paramref name="path"/> is it: the folder it was loaded from, holding its
    /// TASKDATA.XML. An XML file loaded under another name is not a task data folder, so its folder is not the set's.
    /// </summary>
    private DirectoryTaskDataSource? OwnFolderSource(string path) =>
        IsTaskDataName(FileNameOf(_taskDataOriginPath ?? string.Empty)) ? OriginFolderSource(path) : null;

    /// <summary>
    /// The folder source the set was loaded from if <paramref name="path"/> is the folder that holds its XML file. A path that is
    /// spelled differently (in case, through a link or another drive mapping) is checked on the file system, so that
    /// the own folder is never mistaken for another one: that would remove files the set does not carry, and the
    /// reverse would update an unrelated folder in place.
    /// </summary>
    private DirectoryTaskDataSource? OriginFolderSource(string path)
    {
        if (_origin is not DirectoryTaskDataSource source || _originLocation is null)
        {
            return null;
        }

        // Only a folder that holds a file of the same name can be the own folder; others are not probed.
        var canonical = StoragePaths.Canonical(path);
        var isOrigin = string.Equals(canonical, _originLocation, StringComparison.Ordinal)
            || (File.Exists(Path.Combine(canonical, FileNameOf(_taskDataOriginPath!))) && StoragePaths.IsSameFolder(canonical, _originLocation));
        return isOrigin ? source : null;
    }

    /// <summary>
    /// Whether <paramref name="path"/> is the folder passed to load, which holds the set's folder further down (load
    /// searches TASKDATA.XML at any depth). Saving there would put a second set next to the loaded one.
    /// </summary>
    private bool IsLoadFolderAboveTheSet(string path)
    {
        if (_origin is not DirectoryTaskDataSource source)
        {
            return false;
        }

        var root = StoragePaths.Canonical(source.RootPath);
        var canonical = StoragePaths.Canonical(path);
        if (string.Equals(root, _originLocation, StringComparison.Ordinal))
        {
            return false;
        }

        // Only a folder that holds the set's folder at the same place can be the load folder; others are not probed.
        return string.Equals(canonical, root, StringComparison.Ordinal)
            || (Directory.Exists(Path.Combine(canonical, FolderOf(_taskDataOriginPath!).Replace('/', Path.DirectorySeparatorChar)))
                && StoragePaths.IsSameFolder(canonical, root));
    }

    private IOException LoadFolderAboveTheSet(string path) => new(
        $"The set was loaded from '{path}', but lies in '{_originLocation}'. Save it there, or call SaveAsync() without a location to save it back.");

    /// <summary>
    /// Whether <paramref name="path"/> is the zip file the set was loaded from. Case is ignored on every system: not
    /// recognising the own zip would replace it as a whole and lose its entries that are not part of the set, while
    /// mistaking another zip file for it, on a case-sensitive file system, replaces that file as it would anyway, only
    /// with those entries added.
    /// </summary>
    private bool IsOwnZip(string path) =>
        _origin is ZipTaskDataSource && _originLocation is not null && StoragePaths.IsSameFile(StoragePaths.Canonical(path), _originLocation);

    /// <summary>Writes TASKDATA.XML into memory and collects the diagnostics, before anything is written to the target.</summary>
    /// <param name="options">The save options.</param>
    /// <param name="xmlOnly">Whether only TASKDATA.XML is written, leaving the set's other files out.</param>
    /// <param name="keepsUnavailable">Whether the save goes over the own source, where unavailable files are kept unchanged.</param>
    private (SavePlan Plan, List<Diagnostic> Diagnostics) PrepareSave(SaveOptions options, bool xmlOnly, bool keepsUnavailable)
    {
        var linkListDiagnostics = PrepareLinkList(options, xmlOnly, keepsUnavailable);
        var restoreStatedLengths = CorrectStatedLengths();
        var plan = new SavePlan();
        try
        {
            var merge = xmlOnly || options.ExternalFiles == ExternalFilesMode.Merge;
            var snapshot = _placement.Snapshot(string.Empty);
            var diagnostics = WriteXmlFiles(plan, snapshot, options, merge, keepsUnavailable);
            diagnostics.AddRange(linkListDiagnostics);
            // The link list is checked with the task data when it is written: PrepareLinkList gave it its file.
            var linkList = !xmlOnly && _linkList is not null && LinkListFile() is { } file ? (_linkList, file.RelativePath) : ((IsoElement, string)?)null;
            ModelReferences.Check(TaskData, diagnostics, TaskDataFileName, merge ? null : snapshot, linkList, preserve: !options.Normalize);
            FinishPrepare(diagnostics, merge ? null : snapshot, options, xmlOnly, keepsUnavailable);
            return (plan, diagnostics);
        }
        catch
        {
            // A save refused by Strict, or failing while it is prepared, leaves the lengths the model states (so ISOX5014
            // still reports a mismatch). One that fails later, while writing, leaves them corrected.
            restoreStatedLengths();
            plan.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Writes TASKDATA.XML and the external files into memory. Merging writes every element to TASKDATA.XML and leaves
    /// out missing and unreadable files with their references; otherwise each external file that holds content is
    /// written, an unreadable one is kept unchanged where possible, and one that holds nothing any more is left out
    /// together with its reference (and deleted from the own source).
    /// </summary>
    private List<Diagnostic> WriteXmlFiles(SavePlan plan, PlacementSnapshot snapshot, SaveOptions options, bool merge, bool keepsUnavailable)
    {
        var written = merge
            ? []
            : _placement.Files.Where(f => f.IsReadable && snapshot.IsWritten(f, options.DropUnknownContent)).ToList();

        // The fates of the missing and unreadable files come first: a reference is written only to a file that is.
        var fileDiagnostics = new List<Diagnostic>();
        var kept = new HashSet<ExternalFile>();
        foreach (var file in _placement.Files)
        {
            var location = ElementLocation.For(file.References[0], TaskDataFileName);
            if (file.IsMissing)
            {
                fileDiagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.ExternalFileMissing, file.References[0], location, file.FileName, merge ? FileOutcome.LeftOut : FileOutcome.Kept));
                if (!merge)
                {
                    _ = kept.Add(file);
                }
            }
            else if (file.UnreadableReason is { } reason)
            {
                var fate = FileOutcome.LeftOut;
                if (!merge && keepsUnavailable)
                {
                    fate = FileOutcome.KeptUnchanged;
                }
                else if (!merge && file.RawContent is { } raw)
                {
                    plan.ExternalFiles.Add((file, new MemoryStream(raw.Array!, raw.Offset, raw.Count, writable: false, publiclyVisible: true)));
                    fate = FileOutcome.SavedUnchanged;
                }
                else if (!merge && file.SourcePath is not null && ReferenceEquals(_source, _origin))
                {
                    plan.CopiedFromSource.Add(file);
                    fate = FileOutcome.SavedUnchanged;
                }
                else if (!merge)
                {
                    fate = FileOutcome.LeftOutUnreadable;
                }

                if (fate is FileOutcome.KeptUnchanged or FileOutcome.SavedUnchanged)
                {
                    _ = kept.Add(file);
                }

                fileDiagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.ExternalFileUnreadable, new DiagnosticLocation(file.FileName), file.FileName, reason.TrimEnd('.'), fate));
            }
            else if (file.OriginName is not null && !written.Contains(file))
            {
                plan.Dropped.Add(file);
            }
        }

        // Merging writes no reference at all; otherwise a reference that names no file of the set is kept as it is.
        bool WritesReference(IsoExternalFileReference reference) =>
            !merge && (_placement.FileOfReference(reference) is not { } file || written.Contains(file) || kept.Contains(file));

        var children = TaskDataChildren(snapshot, WritesReference, merge, options.Normalize);
        var diagnostics = new List<Diagnostic>(TaskDataXml.Write(
            TaskData,
            plan.TaskData,
            new XmlWriteOptions(
                options.Normalize, options.DropUnknownContent, FilePath: TaskDataFileName, Placement: merge ? null : snapshot, TopLevelSequence: children)));
        if (!merge)
        {
            ReportReferenceNames(diagnostics, TaskDataFileName, WritesReference);
        }

        foreach (var file in written)
        {
            var content = new MemoryStream();
            plan.ExternalFiles.Add((file, content));
            diagnostics.AddRange(TaskDataXml.Write(
                file.Contents,
                content,
                new XmlWriteOptions(options.Normalize, options.DropUnknownContent, ExternalFileVersion, file.FileName, snapshot.ElementsOf(file), snapshot)));
        }

        diagnostics.AddRange(fileDiagnostics);
        plan.ExternalFiles.Sort((a, b) => _placement.Files.IndexOf(a.File).CompareTo(_placement.Files.IndexOf(b.File)));
        plan.Dropped.AddRange(_placement.Removed);
        return diagnostics;
    }

    /// <summary>The version external files are written in: that of the task data, whose rules apply to them.</summary>
    private IsoVersion ExternalFileVersion => TaskData.VersionMajor is IsoVersion.V3 or IsoVersion.V4 ? TaskData.VersionMajor : IsoVersion.V4;

    /// <summary>Adds the diagnostics about the set's other files, and throws if <see cref="SaveOptions.Strict"/> refuses the save.</summary>
    private void FinishPrepare(List<Diagnostic> diagnostics, IElementPlacement? placement, SaveOptions options, bool xmlOnly, bool keepsUnavailable)
    {
        ReportMissingFiles(diagnostics, TaskDataFileName, placement);

        diagnostics.AddRange(_replacedText);
        foreach (var file in _files.Where(f => !f.IsAvailable))
        {
            diagnostics.Add(Diagnostic.Create(
                keepsUnavailable ? IsoXmlDiagnostics.UnavailableFileKept : IsoXmlDiagnostics.FileUnavailable,
                new DiagnosticLocation(file.RelativePath),
                file.RelativePath,
                file.UnavailableReason));
        }

        var leftOut = _files.Count(f => f.IsAvailable);
        if (xmlOnly && leftOut > 0)
        {
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.FilesNotSavedWithXml, new DiagnosticLocation(TaskDataFileName), leftOut));
        }

        if (options.Strict)
        {
            _ = new SaveResult(diagnostics).ThrowIfErrors();
        }
    }

    /// <summary>The XML files of one save, written into memory before anything is written to the target.</summary>
    private sealed class SavePlan : IDisposable
    {
        public MemoryStream TaskData { get; } = new();

        /// <summary>The external files to write: generated, or the unchanged content of an unreadable one.</summary>
        public List<(ExternalFile File, MemoryStream Content)> ExternalFiles { get; } = [];

        /// <summary>Unreadable external files copied unchanged from the source, which is the one the set was loaded from.</summary>
        public List<ExternalFile> CopiedFromSource { get; } = [];

        /// <summary>The external files in the source the set was loaded from that this save leaves out, or removed from the set.</summary>
        public List<ExternalFile> Dropped { get; } = [];

        public void Dispose()
        {
            TaskData.Dispose();
            foreach (var (_, content) in ExternalFiles)
            {
                content.Dispose();
            }
        }
    }

    /// <summary>
    /// Writes the set into a target. A new target gets TASKDATA.XML at its root and the available files next to it.
    /// Over the set's own source (<paramref name="overOrigin"/>), the layout is kept: TASKDATA.XML and the set's
    /// files at their original paths, and every other entry of the source copied unchanged, except files removed from
    /// the set, so nothing else is lost.
    /// </summary>
    private async Task WriteFilesAsync(ITaskDataTarget target, SavePlan plan, bool overOrigin, CancellationToken cancellationToken)
    {
        using (plan)
        {
            var taskDataPath = overOrigin ? _taskDataOriginPath! : TaskDataFileName;
            var available = _files.Where(f => f.IsAvailable).ToList();
            var written = new HashSet<string>(StringComparer.Ordinal);
            var reader = new SetFileReader(this);
            try
            {
                if (overOrigin)
                {
                    await CopyOriginAsync(target, plan, taskDataPath, available, reader, written, cancellationToken).ConfigureAwait(false);
                }

                foreach (var (file, content) in plan.ExternalFiles)
                {
                    var path = overOrigin ? FolderOf(_taskDataOriginPath!) + file.FileName : file.FileName;
                    if (written.Add(path))
                    {
                        await WriteXmlAsync(target, path, content, cancellationToken).ConfigureAwait(false);
                    }
                }

                foreach (var file in plan.CopiedFromSource)
                {
                    var path = overOrigin ? FolderOf(_taskDataOriginPath!) + file.FileName : file.FileName;
                    if (written.Add(path))
                    {
                        await reader.CopyAsync(new SetFile(file.FileName, file.SourcePath!, file.DeclaredLength), target, path, cancellationToken)
                            .ConfigureAwait(false);
                    }
                }

                if (!written.Contains(taskDataPath))
                {
                    await WriteXmlAsync(target, taskDataPath, plan.TaskData, cancellationToken).ConfigureAwait(false);
                }

                foreach (var file in available)
                {
                    var path = overOrigin ? OriginPathOf(file) : file.RelativePath;
                    if (!written.Contains(path))
                    {
                        await reader.CopyAsync(file, target, path, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                await reader.DisposeAsync().ConfigureAwait(false);
            }

            await target.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Writes the entries of the own source into a target that replaces it, in their order: TASKDATA.XML and the set's
    /// files from the set, every other entry unchanged, except the files removed from the set.
    /// </summary>
    private async Task CopyOriginAsync(
        ITaskDataTarget target,
        SavePlan plan,
        string taskDataPath,
        List<SetFile> available,
        SetFileReader reader,
        HashSet<string> written,
        CancellationToken cancellationToken)
    {
        var unlimited = new SizeBudget(long.MaxValue, "LoadOptions.MaxSetSize");
        var setFiles = available.ToDictionary(OriginPathOf, StringComparer.Ordinal);
        var folder = FolderOf(_taskDataOriginPath!);
        var externalFiles = plan.ExternalFiles.ToDictionary(e => folder + e.File.FileName, e => e.Content, StringComparer.Ordinal);
        var removed = new HashSet<string>(_removed.Concat(plan.Dropped.Select(f => f.FileName)).Select(r => folder + r), StringComparer.Ordinal);
        var unavailable = new HashSet<string>(_files.Where(f => !f.IsAvailable).Select(OriginPathOf), StringComparer.Ordinal);
        var originSession = await Batch.BeginAsync(_origin!, cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var entry in await _origin!.ListFilesAsync(cancellationToken).ConfigureAwait(false))
            {
                if (string.Equals(entry.Path, taskDataPath, StringComparison.Ordinal))
                {
                    await WriteXmlAsync(target, taskDataPath, plan.TaskData, cancellationToken).ConfigureAwait(false);
                }
                else if (externalFiles.TryGetValue(entry.Path, out var content))
                {
                    await WriteXmlAsync(target, entry.Path, content, cancellationToken).ConfigureAwait(false);
                }
                else if (setFiles.TryGetValue(entry.Path, out var file))
                {
                    await reader.CopyAsync(file, target, entry.Path, cancellationToken).ConfigureAwait(false);
                }
                else if (removed.Contains(entry.Path))
                {
                    continue;
                }
                else
                {
                    // Not part of the set, or not available: kept as it is, whatever its size.
                    try
                    {
                        await CopyAsync(originSession, entry.Path, entry.Length, target, entry.Path, unlimited, cancellationToken).ConfigureAwait(false);
                    }
                    catch (IsoXmlFormatException ex)
                    {
                        var hint = unavailable.Contains(entry.Path)
                            ? $" It is a file of the set that is not available, which saving back to '{_originLocation}' keeps unchanged, so it must "
                                + $"be readable. Remove it with Files.Remove(\"{FileNameOf(entry.Path)}\") to save the set without it."
                            : $" It is not part of the set, but saving back to '{_originLocation}' keeps every such file unchanged, so it must be "
                                + "readable. Save the set elsewhere to leave it out.";
                        throw new IsoXmlFormatException(ex.Message + hint, ex);
                    }
                }

                _ = written.Add(entry.Path);
            }
        }
        finally
        {
            await originSession.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Updates the source the set was loaded from in place: files added or replaced through <see cref="Files"/> and
    /// files of the set that are missing there are written, files removed from the set are deleted, and TASKDATA.XML
    /// is written last, under the name it has. Nothing else is touched.
    /// </summary>
    private async Task UpdateAsync(IUpdatableTaskDataSource origin, SavePlan plan, List<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        using (plan)
        {
            var update = await origin.BeginUpdateAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // A set that reads its files from the source has them there already; a detached set may hold files
                // that were removed from the source since.
                HashSet<string>? present = null;
                if (!ReferenceEquals(_source, _origin) && _files.Any(f => f.IsAvailable && !f.PendingWrite))
                {
                    present = await ListPresentAsync(origin, cancellationToken).ConfigureAwait(false);
                }

                var target = new UpdateTarget(update);
                var reader = new SetFileReader(this);
                try
                {
                    foreach (var file in _files.Where(f => f.IsAvailable))
                    {
                        var path = OriginPathOf(file);
                        if (file.PendingWrite || (present is not null && !present.Contains(path)))
                        {
                            await reader.CopyAsync(file, target, path, cancellationToken).ConfigureAwait(false);
                        }
                    }
                }
                finally
                {
                    await reader.DisposeAsync().ConfigureAwait(false);
                }

                var originFolder = FolderOf(_taskDataOriginPath!);
                foreach (var (file, content) in plan.ExternalFiles)
                {
                    await WriteXmlAsync(target, originFolder + file.FileName, content, cancellationToken).ConfigureAwait(false);
                }

                foreach (var name in _removed.Concat(plan.Dropped.Select(f => f.FileName)))
                {
                    await update.DeleteAsync(originFolder + name, cancellationToken).ConfigureAwait(false);
                }

                await WriteXmlAsync(target, _taskDataOriginPath!, plan.TaskData, cancellationToken).ConfigureAwait(false);
                await update.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await update.DisposeAsync().ConfigureAwait(false);
            }

            var notRemoved = update is DirectoryTaskDataUpdate folder ? folder.NotRemoved : [];
            AddNotRemoved(notRemoved, diagnostics);
            MarkSavedToOrigin(notRemoved.Select(f => f.Name).ToList(), plan);
        }
    }

    /// <summary>The paths in the own source, ignoring case; none if its folder was deleted since loading.</summary>
    private static async Task<HashSet<string>> ListPresentAsync(ITaskDataSource origin, CancellationToken cancellationToken)
    {
        try
        {
            var listed = await origin.ListFilesAsync(cancellationToken).ConfigureAwait(false);
            return new HashSet<string>(listed.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
        }
        catch (DirectoryNotFoundException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Writes <paramref name="content"/> to a temporary file next to <paramref name="destination"/>, then moves it there.</summary>
    private static async Task ReplaceFileAsync(string destination, Stream content, bool replace, CancellationToken cancellationToken)
    {
        var temp = Path.Combine(Path.GetDirectoryName(destination)!, StoragePaths.TempName(Path.GetFileName(destination)));
        var keepTemp = false;
        try
        {
            using (content)
            {
                var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
                try
                {
                    await content.CopyToAsync(output, 81920, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    await output.DisposeAsync().ConfigureAwait(false);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            StoragePaths.MoveIntoPlace(temp, destination, replace);
        }
        catch (NewContentKeptException)
        {
            keepTemp = true;
            throw;
        }
        finally
        {
            try
            {
                if (!keepTemp)
                {
                    File.Delete(temp);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary file is ignored when sets are loaded.
            }
        }
    }

    private static async Task WriteXmlAsync(ITaskDataTarget target, string path, MemoryStream xml, CancellationToken cancellationToken)
    {
        var output = await target.CreateAsync(path, cancellationToken).ConfigureAwait(false);
        try
        {
            await output.WriteChunkAsync(xml.GetBuffer(), 0, (int)xml.Length, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await output.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Lets the code that writes the set's files into a target also write them into an update.</summary>
    private sealed class UpdateTarget(ITaskDataUpdate update) : ITaskDataTarget
    {
        public ValueTask<Stream> CreateAsync(string path, CancellationToken cancellationToken = default) => update.CreateAsync(path, cancellationToken);

        public ValueTask CommitAsync(CancellationToken cancellationToken = default) => update.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => update.DisposeAsync();
    }

    /// <summary>
    /// Copies the set's files into a target for one save. Files read from the source share one read session and the
    /// size budget of the save. If such a file is damaged or exceeds the size limit, the save fails; the error says
    /// how to save the set without it.
    /// </summary>
    private sealed class SetFileReader(TaskDataSet set) : IAsyncDisposable
    {
        private readonly SizeBudget _budget = new(set._maxSetSize, "LoadOptions.MaxSetSize");
        private IReadSession? _session;

        public async Task CopyAsync(SetFile file, ITaskDataTarget target, string targetPath, CancellationToken cancellationToken)
        {
            try
            {
                if (!file.IsChanged)
                {
                    _session ??= await Batch.BeginAsync(set._source!, cancellationToken).ConfigureAwait(false);
                }

                var input = await set.OpenContentAsync(file, _session, _budget, cancellationToken).ConfigureAwait(false);
                try
                {
                    var copy = await target.CreateAsync(targetPath, cancellationToken).ConfigureAwait(false);
                    try
                    {
                        await input.CopyToAsync(copy, 81920, cancellationToken).ConfigureAwait(false);
                    }
                    finally
                    {
                        await copy.DisposeAsync().ConfigureAwait(false);
                    }
                }
                finally
                {
                    await input.DisposeAsync().ConfigureAwait(false);
                }
            }
            catch (IsoXmlFormatException ex) when (!file.IsChanged)
            {
                throw new IsoXmlFormatException(ex.Message + RemoveHint(file), ex);
            }
            catch (IsoXmlLimitExceededException ex) when (!file.IsChanged)
            {
                throw new IsoXmlLimitExceededException(ex.Message + RemoveHint(file), ex.LimitName, ex.Limit, ex);
            }
        }

        public ValueTask DisposeAsync() => _session?.DisposeAsync() ?? default;

        private static string RemoveHint(SetFile file) =>
            $" To save the set without it, remove it with Files.Remove(\"{file.RelativePath}\"), or load the set with LoadOptions.Detach = true, "
            + "which leaves out such files and reports them.";
    }

    /// <summary>Copies a file from a source into a target, checking its declared length and counting it against the budget.</summary>
    private static async Task CopyAsync(
        IReadSession session, string sourcePath, long? declaredLength, ITaskDataTarget target, string targetPath, SizeBudget budget, CancellationToken cancellationToken)
    {
        var input = await session.OpenReadAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        var counted = new CountingReadStream(input, sourcePath, declaredLength, long.MaxValue, "LoadOptions.MaxSetSize", budget);
        try
        {
            var copy = await target.CreateAsync(targetPath, cancellationToken).ConfigureAwait(false);
            try
            {
                await counted.CopyToAsync(copy, 81920, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await copy.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            await counted.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The path of a set file in the source it was loaded from: next to the original TASKDATA.XML.</summary>
    private string OriginPathOf(SetFile file) => FolderOf(_taskDataOriginPath!) + file.RelativePath;
}
