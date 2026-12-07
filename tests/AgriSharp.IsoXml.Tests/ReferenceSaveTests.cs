using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// The references of a set are checked again when it is saved, as the saved files will hold them: references to
/// elements outside the set, to IDs that do not exist or name another type, and IDs used twice.
/// </summary>
public sealed class ReferenceSaveTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string LinkList =
        """
        <ISO11783LinkList VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">
          <LGP A="LGP1" B="1"><LNK A="CTR1" B="{c4a92dc2-1e83-4e82-ab0b-8c108ba733af}"/></LGP>
        </ISO11783LinkList>
        """;

    private static async Task<TaskDataSet> Load(string body, params (string Name, string Content)[] files)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + body + "</ISO11783_TaskData>"));
        foreach (var (name, content) in files)
        {
            store.SetFile(name, Encoding.UTF8.GetBytes(content));
        }

        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }

    private static async Task<(IReadOnlyList<Diagnostic> Diagnostics, string TaskData)> Save(TaskDataSet set, SaveOptions? options = null)
    {
        var target = new MemoryTaskDataStore();
        var result = await set.SaveAsync(target, options, Ct);
        return (result.Diagnostics, Encoding.UTF8.GetString(target.GetFile("TASKDATA.XML")));
    }

    private static string[] Messages(IEnumerable<Diagnostic> diagnostics, DiagnosticDescriptor descriptor) =>
        diagnostics.Where(d => d.Descriptor == descriptor).Select(d => d.Message).ToArray();

    [Fact]
    public async Task A_reference_to_a_removed_element_is_reported_and_its_id_written()
    {
        var set = await Load("""<CTR A="CTR1" B="Miller"/><TSK A="TSK1" C="CTR1" G="1"/>""");
        set.TaskData.Customers.Clear();

        var (diagnostics, xml) = await Save(set);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(IsoXmlDiagnostics.ReferenceOutsideSet, diagnostic.Descriptor);
        Assert.Equal(
            "IsoTask.Customer (TSK.C) references the CTR 'CTR1', which is not part of the set (removed, or from another set); its ID is written",
            diagnostic.Message);
        Assert.Equal(("TASKDATA.XML", "ISO11783_TaskData/TSK[0]"), (diagnostic.Location.FilePath, diagnostic.Location.ElementPath));
        Assert.Contains("""C="CTR1" """, xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reference_to_an_element_of_another_set_is_reported_even_if_the_set_has_its_id()
    {
        var set = await Load("""<CTR A="CTR1" B="Miller"/><TSK A="TSK1" G="1"/>""");
        set.TaskData.Tasks[0].Customer = new IsoCustomer { Id = IsoId.Parse("CTR1"), LastName = "Other" };

        var (diagnostics, _) = await Save(set);

        Assert.Equal(IsoXmlDiagnostics.ReferenceOutsideSet, Assert.Single(diagnostics).Descriptor);
    }

    [Fact]
    public async Task A_reference_to_an_element_of_the_set_is_not_reported()
    {
        var set = await Load("""<CTR A="CTR1" B="Miller"/><TSK A="TSK1" G="1"/>""");
        var customer = new IsoCustomer { Id = IsoId.Parse("CTR2"), LastName = "New" };
        set.TaskData.Customers.Add(customer);
        set.TaskData.Tasks[0].Customer = customer;

        var (diagnostics, _) = await Save(set);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_unresolved_reference_is_reported_on_every_save()
    {
        var set = await Load("""<TSK A="TSK1" C="CTR9" G="1"/>""");

        var (first, _) = await Save(set);
        var (second, xml) = await Save(set);

        Assert.Equal(["IsoTask.Customer (TSK.C) references 'CTR9', which does not exist"], Messages(first, IsoXmlDiagnostics.UnresolvedReference));
        Assert.Equal(["IsoTask.Customer (TSK.C) references 'CTR9', which does not exist"], Messages(second, IsoXmlDiagnostics.UnresolvedReference));
        Assert.Contains("""C="CTR9" """, xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unresolved_reference_is_not_reported_once_the_set_has_its_element()
    {
        var set = await Load("""<TSK A="TSK1" C="CTR9" G="1"/>""");
        set.TaskData.Customers.Add(new IsoCustomer { Id = IsoId.Parse("CTR9"), LastName = "Late" });

        var (diagnostics, _) = await Save(set);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_reference_to_an_element_of_another_type_is_reported_on_save()
    {
        var set = await Load("""<FRM A="FRM1" B="Farm"/><TSK A="TSK1" C="FRM1" G="1"/>""");

        var (diagnostics, _) = await Save(set);

        Assert.Equal(["IsoTask.Customer (TSK.C) references 'FRM1', which is a FRM, not a CTR"], Messages(diagnostics, IsoXmlDiagnostics.ReferenceTypeMismatch));
    }

    [Fact]
    public async Task An_id_added_twice_in_code_is_reported()
    {
        var set = await Load("""<TSK A="TSK1" G="1"/>""");
        set.TaskData.Tasks.Add(new IsoTask { Id = IsoId.Parse("TSK1"), Status = IsoTaskStatus.Planned });

        var (diagnostics, _) = await Save(set);

        Assert.Equal(["The ID 'TSK1' is used more than once; references resolve to the first element"], Messages(diagnostics, IsoXmlDiagnostics.DuplicateId));
    }

    [Fact]
    public async Task Ids_that_differ_only_in_spelling_are_one_id_when_normalized()
    {
        var set = await Load("""<CTR A="CTR1" B="First"/><CTR A="CTR01" B="Second"/>""");

        var (preserved, _) = await Save(set);
        var (normalized, _) = await Save(set, new SaveOptions { Normalize = true });

        Assert.Equal(IsoXmlDiagnostics.IdsDifferOnlyInSpelling, Assert.Single(preserved).Descriptor);
        Assert.Equal(IsoXmlDiagnostics.DuplicateId, Assert.Single(normalized).Descriptor);
    }

    [Fact]
    public async Task A_numeric_match_is_reported_while_its_spelling_is_kept()
    {
        var set = await Load("""<CTR A="CTR1" B="Miller"/><TSK A="TSK1" C="CTR01" G="1"/>""");

        var (preserved, kept) = await Save(set);
        var (normalized, canonical) = await Save(set, new SaveOptions { Normalize = true });

        Assert.Equal(["IsoTask.Customer (TSK.C) references 'CTR01', which matches 'CTR1' only numerically"], Messages(preserved, IsoXmlDiagnostics.ReferenceMatchedNumerically));
        Assert.Contains("""C="CTR01" """, kept, StringComparison.Ordinal);
        Assert.Empty(normalized);
        Assert.Contains("""C="CTR1" """, canonical, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_strict_save_refuses_a_reference_outside_the_set()
    {
        var set = await Load("""<CTR A="CTR1" B="Miller"/><TSK A="TSK1" C="CTR1" G="1"/>""");
        set.TaskData.Customers.Clear();

        _ = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct));
    }

    [Fact]
    public async Task References_into_external_files_are_checked_with_their_files()
    {
        var set = await Load(
            """<XFR A="CTR00001" B="1"/><TSK A="TSK1" C="CTR1" G="1"/>""",
            ("CTR00001.XML", """<XFC><CTR A="CTR1" B="Miller"/><CTR A="CTR2" B="Other"/></XFC>"""));
        set.TaskData.Customers[1].Id = IsoId.Parse("CTR1");

        var (diagnostics, _) = await Save(set);

        var duplicate = Assert.Single(diagnostics);
        Assert.Equal(IsoXmlDiagnostics.DuplicateId, duplicate.Descriptor);
        Assert.Equal("CTR00001.XML", duplicate.Location.FilePath);
    }

    [Fact]
    public async Task A_link_to_a_removed_element_is_reported_in_the_link_list()
    {
        var set = await Load("""<AFE A="LINKLIST.XML" B="2" C="" D="1"/><CTR A="CTR1" B="Miller"/>""", ("LINKLIST.XML", LinkList));
        set.TaskData.Customers.Clear();

        var (diagnostics, _) = await Save(set);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(IsoXmlDiagnostics.ReferenceOutsideSet, diagnostic.Descriptor);
        Assert.Equal("LINKLIST.XML", diagnostic.Location.FilePath);
    }

    [Fact]
    public async Task A_link_list_left_out_of_an_xml_only_save_is_not_checked()
    {
        var set = await Load("""<AFE A="LINKLIST.XML" B="2" C="" D="1"/><CTR A="CTR1" B="Miller"/>""", ("LINKLIST.XML", LinkList));
        set.TaskData.Customers.Clear();

        var result = await set.SaveXmlAsync(new MemoryStream(), cancellationToken: Ct);

        Assert.DoesNotContain(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ReferenceOutsideSet);
    }

    [Fact]
    public async Task Links_to_elements_in_external_files_are_not_reported()
    {
        var set = await Load(
            """<AFE A="LINKLIST.XML" B="2" C="" D="1"/><XFR A="CTR00001" B="1"/>""",
            ("CTR00001.XML", """<XFC><CTR A="CTR1" B="Miller"/></XFC>"""),
            ("LINKLIST.XML", LinkList));

        var (diagnostics, _) = await Save(set);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_reference_outside_the_set_is_reported_with_the_spelling_it_is_written_in()
    {
        var set = await Load("""<CTR A="CTR01" B="Miller"/><TSK A="TSK1" C="CTR001" G="1"/>""");
        set.TaskData.Customers.Clear();

        var (preserved, kept) = await Save(set);
        var (normalized, canonical) = await Save(set, new SaveOptions { Normalize = true });

        Assert.StartsWith("IsoTask.Customer (TSK.C) references the CTR 'CTR001'", Assert.Single(Messages(preserved, IsoXmlDiagnostics.ReferenceOutsideSet)), StringComparison.Ordinal);
        Assert.Contains("""C="CTR001" """, kept, StringComparison.Ordinal);
        Assert.StartsWith("IsoTask.Customer (TSK.C) references the CTR 'CTR1'", Assert.Single(Messages(normalized, IsoXmlDiagnostics.ReferenceOutsideSet)), StringComparison.Ordinal);
        Assert.Contains("""C="CTR1" """, canonical, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ExternalFilesMode.Preserve, "TSK00001.XML")]
    [InlineData(ExternalFilesMode.Merge, "TASKDATA.XML")]
    public async Task A_reference_is_located_in_the_file_it_is_written_to(ExternalFilesMode mode, string file)
    {
        var set = await Load(
            """<XFR A="TSK00001" B="1"/><CTR A="CTR1" B="Miller"/>""",
            ("TSK00001.XML", """<XFC><TSK A="TSK1" C="CTR1" G="1"/></XFC>"""));
        set.TaskData.Customers.Clear();

        var (diagnostics, _) = await Save(set, new SaveOptions { ExternalFiles = mode });

        Assert.Equal(file, Assert.Single(diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ReferenceOutsideSet).Location.FilePath);
    }

    [Fact]
    public async Task A_reference_into_an_unreadable_external_file_stays_unresolved_when_the_file_is_kept()
    {
        var set = await Load(
            """<XFR A="CTR00001" B="1"/><TSK A="TSK1" C="CTR1" G="1"/>""",
            ("CTR00001.XML", """<XFC><CTR A="CTR1" B="Miller"></XFC>"""));

        var (diagnostics, _) = await Save(set);

        Assert.Equal(["IsoTask.Customer (TSK.C) references 'CTR1', which does not exist"], Messages(diagnostics, IsoXmlDiagnostics.UnresolvedReference));
        Assert.Contains(diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ExternalFileUnreadable);
    }
}
