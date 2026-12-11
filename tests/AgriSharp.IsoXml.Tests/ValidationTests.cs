using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// <see cref="TaskDataSet.ValidateAsync"/> checks a set without saving or changing it: its structure and references as a save
/// checks them, and the state of its files as loading reports it.
/// </summary>
public sealed class ValidationTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(TaskDataSet Set, MemoryTaskDataStore Store)> Load(string body, params (string Name, byte[] Content)[] files)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + body + "</ISO11783_TaskData>"));
        foreach (var (name, content) in files)
        {
            store.SetFile(name, content);
        }

        return ((await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet, store);
    }

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    private static string[] Codes(IEnumerable<Diagnostic> diagnostics) => diagnostics.Select(d => d.Code).OrderBy(c => c, System.StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task A_valid_set_gives_no_diagnostics()
    {
        var (set, _) = await Load("""<CTR A="CTR1" B="Miller"/><TSK A="TSK1" C="CTR1" G="1"/>""");

        var result = (await set.ValidateAsync(cancellationToken: Ct));

        Assert.Empty(result.Diagnostics);
        Assert.False(result.HasErrors);
        Assert.Same(result, result.ThrowIfErrors());
    }

    [Fact]
    public async Task Structure_and_references_are_reported_as_a_save_reports_them()
    {
        var (set, _) = await Load("""<CTR A="CTR1" B="Miller"/><TSK A="TSK1" C="CTR1" G="1"><TLG A="TLG1" C="1"/></TSK>""");
        set.TaskData.Customers.Clear();

        var validated = (await set.ValidateAsync(cancellationToken: Ct));
        var saved = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        // The TimeLog's files are missing, too.
        Assert.Equal(["ISOX1012", "ISOX2013", "ISOX5013", "ISOX5013"], Codes(validated.Diagnostics));
        Assert.Equal(
            saved.Diagnostics.Where(d => d.Code is "ISOX1012" or "ISOX2013").Select(d => (d.Message, d.Location)),
            validated.Diagnostics.Where(d => d.Code is "ISOX1012" or "ISOX2013").Select(d => (d.Message, d.Location)));
        _ = Assert.Throws<IsoXmlDiagnosticsException>(() => validated.ThrowIfErrors());
    }

    [Fact]
    public async Task Normalize_checks_ids_in_their_canonical_spelling()
    {
        var (set, _) = await Load("""<CTR A="CTR1" B="First"/><CTR A="CTR01" B="Second"/>""");

        var preserved = (await set.ValidateAsync(cancellationToken: Ct));
        var normalized = (await set.ValidateAsync(new ValidationOptions { Normalize = true }, Ct));

        Assert.Equal([IsoXmlDiagnostics.IdsDifferOnlyInSpelling], preserved.Diagnostics.Select(d => d.Descriptor));
        Assert.Equal([IsoXmlDiagnostics.DuplicateId], normalized.Diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public async Task A_stated_file_length_that_differs_is_reported_and_not_corrected()
    {
        var (set, _) = await Load("""<AFE A="HANDBOOK.PDF" B="2" C="" D="1" F="5"/>""", ("HANDBOOK.PDF", [1, 2, 3]));

        var result = (await set.ValidateAsync(cancellationToken: Ct));

        Assert.Equal(IsoXmlDiagnostics.FileLengthMismatch, Assert.Single(result.Diagnostics).Descriptor);
        Assert.Equal(5u, set.TaskData.AttachedFiles[0].FileLength);
    }

    [Fact]
    public async Task A_strict_save_that_fails_leaves_the_stated_file_length_as_it_was()
    {
        // The task references a customer the set does not have: an error, so a strict save refuses.
        var (set, _) = await Load("""<AFE A="HANDBOOK.PDF" B="2" C="" D="1" F="05"/><TSK A="TSK1" C="CTR9" G="1"/>""", ("HANDBOOK.PDF", [1, 2, 3]));

        await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct));
        var result = await set.ValidateAsync(cancellationToken: Ct);

        Assert.Equal(5u, set.TaskData.AttachedFiles[0].FileLength);
        Assert.Equal("05", set.TaskData.AttachedFiles[0].GetRawValue("F"));
        Assert.Contains(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.FileLengthMismatch);
    }

    [Fact]
    public async Task A_stated_file_length_the_schema_does_not_allow_is_reported_although_a_save_corrects_it()
    {
        var (set, _) = await Load("""<AFE A="HANDBOOK.PDF" B="2" C="" D="1" F="4294967295"/>""", ("HANDBOOK.PDF", [1, 2, 3]));

        var validated = (await set.ValidateAsync(cancellationToken: Ct));
        var saved = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Equal(["ISOX1010", "ISOX5014"], Codes(validated.Diagnostics));
        Assert.Empty(saved.Diagnostics);
        Assert.Equal(3u, set.TaskData.AttachedFiles[0].FileLength);
    }

    [Fact]
    public async Task External_files_that_are_missing_or_unreadable_are_reported_as_kept()
    {
        var (set, _) = await Load(
            """<XFR A="CTR00001" B="1"/><XFR A="FRM00001" B="1"/>""",
            ("FRM00001.XML", Text("<XFC><FRM A=\"FRM1\" B=\"Farm\"></XFC>")));

        var result = (await set.ValidateAsync(cancellationToken: Ct));

        var missing = Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ExternalFileMissing);
        Assert.EndsWith("the reference is kept", missing.Message, System.StringComparison.Ordinal);
        var unreadable = Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable);
        Assert.EndsWith("it is kept", unreadable.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_link_list_is_reported_as_kept_and_no_file_is_added()
    {
        var (set, _) = await Load("""<AFE A="LINKLIST.XML" B="2" C="" D="1"/>""", ("LINKLIST.XML", Text("<ISO11783LinkList")));
        var files = set.Files.Count;

        var result = (await set.ValidateAsync(cancellationToken: Ct));

        var diagnostic = Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.LinkListUnreadable);
        Assert.EndsWith("the file is kept", diagnostic.Message, System.StringComparison.Ordinal);
        Assert.Equal(files, set.Files.Count);
    }

    [Fact]
    public async Task A_new_link_list_is_checked_as_a_save_checks_it()
    {
        var (set, _) = await Load("""<CTR A="CTR1" B="Miller"/>""");
        set.LinkList = new Model.IsoLinkList { ManagementSoftwareManufacturer = "FMIS", ManagementSoftwareVersion = "1.0" };

        var result = (await set.ValidateAsync(cancellationToken: Ct));
        var saved = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        // The new link list has no versions and software yet: both report its missing attributes, nothing else.
        Assert.Equal(Codes(saved.Diagnostics), Codes(result.Diagnostics));
        Assert.All(result.Diagnostics, d => Assert.Equal(IsoXmlDiagnostics.MissingRequiredAttribute, d.Descriptor));
    }

    [Fact]
    public async Task A_link_list_that_replaces_a_removed_one_is_checked_at_the_path_a_save_writes_it_to()
    {
        var (set, _) = await Load(
            """<AFE A="linklist.xml" B="2" C="" D="1"/><CTR A="CTR1" B="Miller"/>""",
            ("linklist.xml", Text("""<ISO11783LinkList VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1"><LGP A="LGP1" B="1"><LNK A="CTR1" B="{c4a92dc2-1e83-4e82-ab0b-8c108ba733af}"/></LGP></ISO11783LinkList>""")));
        set.LinkList = null;
        set.LinkList = new Model.IsoLinkList { ManagementSoftwareManufacturer = "FMIS", ManagementSoftwareVersion = "1.0" };

        var result = (await set.ValidateAsync(cancellationToken: Ct));
        var target = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Contains("linklist.xml", target.Paths);
        // The lower-case name breaks AFE.A's pattern; the new link list's missing attributes are placed in its file.
        var missing = result.Diagnostics.Where(d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute).ToList();
        Assert.NotEmpty(missing);
        Assert.All(missing, d => Assert.Equal("linklist.xml", d.Location.FilePath));
        Assert.Contains(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.PatternMismatch);
        Assert.Equal(saved.Diagnostics.Select(d => (d.Code, d.Location)), result.Diagnostics.Select(d => (d.Code, d.Location)));
    }
}
