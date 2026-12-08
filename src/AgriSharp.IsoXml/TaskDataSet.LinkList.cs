using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    /// <summary>The name of the link list file.</summary>
    private const string LinkListFileName = "LINKLIST.XML";

    private IsoLinkList? _linkList;

    /// <summary>Why the loaded link list could not be read, while it is kept unchanged; <see langword="null"/> otherwise.</summary>
    private string? _linkListUnreadable;

    /// <summary>
    /// The link list (<c>LINKLIST.XML</c>, version 4): further identifiers of elements of the task data, such as UUIDs.
    /// <see langword="null"/> if the set has none, or if its file cannot be read (reported as
    /// <see cref="IsoXmlDiagnostics.LinkListUnreadable"/>) or is not available; such a file is kept unchanged until the
    /// property is set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The link list is loaded from the file <c>LINKLIST.XML</c> next to <c>TASKDATA.XML</c> (its name matched ignoring
    /// case), and saved to it under the name it has; the file is not one of <see cref="Files"/>. When a single XML file
    /// is loaded by its path, the link list belongs to the set only if an attached file names it. Its links refer to
    /// elements in <c>TASKDATA.XML</c> and in the external files. Its header (versions, software, origin) is its own,
    /// separate from <see cref="TaskData"/>'s.
    /// </para>
    /// <para>
    /// The file is always written as version 4, the only version its schema has; in a version 3 set, the attached file
    /// that announces it is reported as not defined in version 3.
    /// </para>
    /// <para>
    /// The task data announces the file with an attached file (<c>AFE</c>). Setting a link list adds one if the task
    /// data has none for the file (to keep and return, file type 1, no manufacturer GLN); setting <see langword="null"/>
    /// removes the attached file and, when the set is saved back to its source, the file. A loaded link list that no
    /// attached file announces is saved as it is, without adding one.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The set was loaded from a single XML file by its path, and a file <c>LINKLIST.XML</c> lies next to it without being
    /// part of the set, so saving back would overwrite it.
    /// </exception>
    public IsoLinkList? LinkList
    {
        get => _linkList;
        set
        {
            if (value is not null && LinkListFile() is null)
            {
                CheckNotNextToSet(LinkListFileName, nameof(value));
            }

            _linkList = value;
            _linkListUnreadable = null;
            if (value is null)
            {
                if (LinkListFile() is { } file)
                {
                    _ = _files.Remove(file);
                    if (file.FromOrigin)
                    {
                        _removed.Add(file.RelativePath);
                    }
                }

                foreach (var attached in TaskData.AttachedFiles.Where(a => IsLinkListName(a.FileNameWithExtension)).ToList())
                {
                    _ = TaskData.AttachedFiles.Remove(attached);
                }
            }
            else
            {
                AnnounceLinkList();
            }
        }
    }

    /// <summary>Whether a file name is that of the link list, ignoring case.</summary>
    private static bool IsLinkListName(string name) => string.Equals(name, LinkListFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>The file of the link list, if the set has one.</summary>
    private SetFile? LinkListFile() => _files.FirstOrDefault(f => IsLinkListName(f.RelativePath));

    /// <summary>
    /// The path the link list is saved to: that of its file, or of the file it had when it was set to
    /// <see langword="null"/>, or <c>LINKLIST.XML</c>.
    /// </summary>
    private string LinkListPath() => LinkListFile()?.RelativePath ?? _removed.Find(IsLinkListName) ?? LinkListFileName;

    /// <summary>Adds the attached file that announces the link list if the task data has none.</summary>
    private void AnnounceLinkList()
    {
        var name = LinkListPath();
        if (!TaskData.AttachedFiles.Any(a => IsLinkListName(a.FileNameWithExtension)))
        {
            TaskData.AttachedFiles.Add(new IsoAttachedFile
            {
                FileNameWithExtension = name,
                Preserve = IsoAttachedFilePreserve.PreserveAndReturn,
                ManufacturerGln = string.Empty,
                FileType = 1,
            });
        }
    }

    /// <summary>
    /// Reads the link list from the set's files, if there is one; the file stays among them, hidden from
    /// <see cref="Files"/>. A file that cannot be read is reported and kept unchanged.
    /// </summary>
    /// <returns>The link list, why it cannot be read, and the bytes read, if any.</returns>
    private static async Task<(IsoLinkList? LinkList, string? Unreadable, ArraySegment<byte>? Bytes)> LoadLinkListAsync(
        ITaskDataSource source,
        List<SetFile> files,
        LoadOptions options,
        List<Diagnostic> diagnostics,
        List<Diagnostic> replacedText,
        CancellationToken cancellationToken)
    {
        var file = files.FirstOrDefault(f => IsLinkListName(f.RelativePath));
        if (file is null)
        {
            return (null, null, null);
        }

        file.IsHidden = true;
        if (!file.IsAvailable)
        {
            return (null, null, null);
        }

        ArraySegment<byte>? bytes = null;
        try
        {
            var (read, decoded) = await ReadXmlFileAsync(source, file.SourcePath, file.DeclaredLength, options, diagnostics, replacedText, cancellationToken)
                .ConfigureAwait(false);
            bytes = read;
            using (decoded.Reader)
            {
                var (linkList, parseDiagnostics) = TaskDataXml.ParseLinkList(decoded.Reader, file.SourcePath);
                diagnostics.AddRange(parseDiagnostics);
                return (linkList, null, bytes);
            }
        }
        catch (Exception ex) when (ex is IsoXmlFormatException or IsoXmlLimitExceededException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.LinkListUnreadable, new DiagnosticLocation(file.SourcePath), file.RelativePath, ex.Message.TrimEnd('.'), FileOutcome.Kept));
            return (null, ex.Message, bytes);
        }
    }

    /// <summary>
    /// Writes the link list into its file before a save, or reports the unreadable one that is kept. The file is hidden,
    /// so writing its content before the save is known to succeed, or for a save that leaves it out, changes nothing
    /// visible.
    /// </summary>
    private List<Diagnostic> PrepareLinkList(SaveOptions options, bool xmlOnly, bool keepsUnavailable)
    {
        var diagnostics = new List<Diagnostic>();
        if (_linkListUnreadable is { } reason)
        {
            var kept = LinkListFile();
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.LinkListUnreadable,
                new DiagnosticLocation(kept?.RelativePath ?? LinkListFileName),
                kept?.RelativePath ?? LinkListFileName,
                reason.TrimEnd('.'),
                // A link list that a detached set could not read at all is not available: there is nothing to save.
                xmlOnly ? FileOutcome.LeftOut
                : keepsUnavailable ? FileOutcome.KeptUnchanged
                : kept is { IsAvailable: true } ? FileOutcome.SavedUnchanged
                : FileOutcome.LeftOutUnreadable));
            return diagnostics;
        }

        if (_linkList is null)
        {
            return diagnostics;
        }

        var file = LinkListFile();
        if (file is null)
        {
            var removed = _removed.FindIndex(IsLinkListName);
            if (removed >= 0)
            {
                file = new SetFile(_removed[removed], fromOrigin: true);
                _removed.RemoveAt(removed);
            }
            else
            {
                file = new SetFile(LinkListFileName, fromOrigin: false);
            }

            file.IsHidden = true;
            _files.Add(file);
        }

        using var content = new MemoryStream();
        diagnostics.AddRange(TaskDataXml.Write(
            _linkList, content, new XmlWriteOptions(options.Normalize, options.DropUnknownContent, IsoVersion.V4, file.RelativePath)));
        file.Replace(new ArraySegment<byte>(content.ToArray()));
        return diagnostics;
    }
}
