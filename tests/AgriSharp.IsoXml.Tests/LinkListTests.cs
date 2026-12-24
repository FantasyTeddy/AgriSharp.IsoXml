using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// The link list (<c>LINKLIST.XML</c>, root <c>ISO11783LinkList</c> with <c>LGP</c> and <c>LNK</c>): loaded into
/// <see cref="TaskDataSet.LinkList"/>, its links resolved across the task data and the external files, saved back,
/// and announced by an attached file (<c>AFE</c>).
/// </summary>
public sealed class LinkListTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string TaskData = Root
        + """<AFE A="LINKLIST.XML" B="2" C="" D="1"/>"""
        + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="52.1" D="7.1" G="PNT1"/></PFD>"""
        + """<XFR A="CTR00001" B="1"/>"""
        + "</ISO11783_TaskData>";

    private const string Customers = """<XFC><CTR A="CTR1" B="Miller"/></XFC>""";

    private const string LinkList =
        """
        <ISO11783LinkList VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">
          <LGP A="LGP1" B="1" E="UUIDs">
            <LNK A="PFD1" B="{2456b36f-0ade-43d3-a1c1-3fcedcbe98c6}"/>
            <LNK A="CTR1" B="{c4a92dc2-1e83-4e82-ab0b-8c108ba733af}" C="Customer"/>
            <LNK A="PNT1" B="{56bccede-6c0d-4916-9958-149352c0490e}"/>
          </LGP>
          <LGP A="LGP2" B="3" C="https://example.org" D="https://example.org/fields">
            <LNK A="PFD1" B="https://example.org/fields/1"/>
          </LGP>
        </ISO11783LinkList>
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_link_list_is_loaded_and_its_links_resolve_across_task_data_and_external_files()
    {
        var result = await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        var set = result.TaskDataSet;
        var list = Assert.IsType<IsoLinkList>(set.LinkList);
        Assert.Equal((IsoVersion.V4, (byte)3, IsoDataTransferOrigin.Fmis), (list.VersionMajor, list.VersionMinor, list.DataTransferOrigin));
        Assert.Equal([IsoLinkGroupType.Uuids, IsoLinkGroupType.UniqueResolvableUris], list.Groups.Select(g => g.Type));
        Assert.Equal(("https://example.org", "https://example.org/fields"), (list.Groups[1].ManufacturerGln, list.Groups[1].Namespace));
        var links = list.Groups[0].Links;
        Assert.Same(set.TaskData.Partfields[0], links[0].Element!.Target);
        Assert.Same(set.TaskData.Customers[0], links[1].Element!.Target);
        Assert.Same(set.TaskData.Partfields[0].Points[0], links[2].Element!.Target);
        Assert.Equal("Customer", links[1].Designator);
        Assert.Same(set.TaskData.Partfields[0], list.Groups[1].Links[0].Element!.Target);
        Assert.DoesNotContain(set.Files, f => f.Name == "LINKLIST.XML");
        Assert.False(set.Files.Contains("LINKLIST.XML"));
    }

    [Fact]
    public async Task The_link_list_round_trips_unchanged_under_its_own_name()
    {
        var source = Store(linkListName: "LINKLIST.xml");
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;

        var target = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Empty(saved.Diagnostics);
        Assert.Equal(Canonical(LinkList), Canonical(Text(target, "LINKLIST.xml")));
        Assert.Equal(Canonical(TaskData), Canonical(Text(target, "TASKDATA.XML")));
    }

    [Fact]
    public async Task A_link_follows_its_element_when_the_id_changes()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        set.TaskData.Customers[0].Id = new IsoId("CTR", 7);

        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Contains("""<LNK A="CTR7" """, Text(target, "LINKLIST.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Links_to_element_types_the_schema_does_not_list_are_reported_and_kept_as_written()
    {
        var list = LinkList.With("""<LNK A="PNT1" """, """<LNK A="TLG00001" """);
        var result = await TaskDataSet.LoadAsync(Store(linkList: list), cancellationToken: Ct);

        var invalid = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.InvalidAttributeValue, invalid.Descriptor);
        Assert.Equal("LINKLIST.XML", invalid.Location.FilePath);
        Assert.Null(result.TaskDataSet.LinkList!.Groups[0].Links[2].Element);

        var target = new MemoryTaskDataStore();
        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);
        Assert.Contains("""<LNK A="TLG00001" """, Text(target, "LINKLIST.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Validation_names_the_link_list_of_a_set_in_a_folder_as_loading_does()
    {
        var list = LinkList.With("""<LNK A="PNT1" """, """<LNK A="PNT9" """);
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        store.SetFile("TASKDATA/CTR00001.XML", Encoding.UTF8.GetBytes(Customers));
        store.SetFile("TASKDATA/LINKLIST.XML", Encoding.UTF8.GetBytes(list));
        var result = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);

        var validation = await result.TaskDataSet.ValidateAsync(cancellationToken: Ct);

        var loaded = Assert.Single(result.Diagnostics).Location;
        Assert.Equal(("TASKDATA/LINKLIST.XML", "ISO11783LinkList/LGP[0]/LNK[2]"), (loaded.FilePath, loaded.ElementPath));
        Assert.Equal(loaded with { Line = null, Column = null }, Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.UnresolvedReference).Location);
    }

    [Fact]
    public async Task An_unresolved_link_is_reported_in_the_link_list()
    {
        var list = LinkList.With("""<LNK A="PNT1" """, """<LNK A="PNT9" """);
        var result = await TaskDataSet.LoadAsync(Store(linkList: list), cancellationToken: Ct);

        var unresolved = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.UnresolvedReference, unresolved.Descriptor);
        Assert.Equal(("LINKLIST.XML", "ISO11783LinkList/LGP[0]/LNK[2]"), (unresolved.Location.FilePath, unresolved.Location.ElementPath));
        Assert.Equal(new IsoId("PNT", 9), result.TaskDataSet.LinkList!.Groups[0].Links[2].Element!.Id);
    }

    [Fact]
    public async Task Setting_a_link_list_announces_it_and_saving_writes_it()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.ManagementSoftwareManufacturer = "FMIS";
        set.TaskData.ManagementSoftwareVersion = "1.0";
        var customer = new IsoCustomer { Id = new IsoId("CTR", 1), LastName = "Miller" };
        set.TaskData.Customers.Add(customer);
        var link = new IsoLink { Element = customer, Value = "{b85b4fef-25ae-492f-891d-70ac7fe96843}" };
        var group = new IsoLinkGroup { Id = new IsoId("LGP", 1), Type = IsoLinkGroupType.Uuids };
        group.Links.Add(link);
        var list = new IsoLinkList
        {
            VersionMajor = IsoVersion.V4,
            VersionMinor = 3,
            ManagementSoftwareManufacturer = "FMIS",
            ManagementSoftwareVersion = "1.0",
            DataTransferOrigin = IsoDataTransferOrigin.Fmis,
        };
        list.Groups.Add(group);

        set.LinkList = list;
        set.LinkList = list;
        var target = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Empty(saved.Diagnostics);
        var attached = Assert.Single(set.TaskData.AttachedFiles);
        Assert.Equal(("LINKLIST.XML", IsoAttachedFilePreserve.PreserveAndReturn, "", (byte)1), (attached.FileNameWithExtension, attached.Preserve, attached.ManufacturerGln, attached.FileType));
        Assert.Null(attached.FileLength);
        Assert.Contains("""<LNK A="CTR1" B="{b85b4fef-25ae-492f-891d-70ac7fe96843}" />""", Text(target, "LINKLIST.XML"), StringComparison.Ordinal);
        Assert.Empty(set.Files);
    }

    [Fact]
    public async Task Removing_the_link_list_removes_its_attached_file_and_deletes_the_file_when_saved_back()
    {
        var source = Store();
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;

        set.LinkList = null;
        var saved = await set.SaveAsync(cancellationToken: Ct);

        Assert.Empty(saved.Diagnostics);
        Assert.Empty(set.TaskData.AttachedFiles);
        Assert.DoesNotContain("LINKLIST.XML", source.Paths);
        Assert.DoesNotContain("AFE", Text(source, "TASKDATA.XML"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_list_that_no_attached_file_announces_is_loaded_and_saved_without_adding_one()
    {
        var source = Store(taskData: TaskData.With("""<AFE A="LINKLIST.XML" B="2" C="" D="1"/>""", ""));
        var set = (await TaskDataSet.LoadAsync(source, cancellationToken: Ct)).TaskDataSet;

        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.NotNull(set.LinkList);
        Assert.Empty(set.TaskData.AttachedFiles);
        Assert.Equal(Canonical(LinkList), Canonical(Text(target, "LINKLIST.XML")));
    }

    [Fact]
    public async Task A_link_list_that_a_detached_set_could_not_read_at_all_is_reported_as_left_out()
    {
        var source = Store(linkList: LinkList + new string(' ', 5000));
        var options = new LoadOptions { Detach = true, MaxXmlFileSize = 1000, MaxSetSize = 2000 };
        var set = (await TaskDataSet.LoadAsync(source, options, Ct)).TaskDataSet;

        var target = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(target, cancellationToken: Ct);

        var unreadable = Assert.Single(saved.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.LinkListUnreadable);
        Assert.Equal(FileOutcome.LeftOutUnreadable, unreadable.Arguments[2]);
        Assert.DoesNotContain("LINKLIST.XML", target.Paths);
    }

    [Fact]
    public async Task A_link_list_nested_too_deep_is_reported_as_unreadable()
    {
        var source = Store(linkList: "<ISO11783LinkList>" + TestText.Nested(256) + "</ISO11783LinkList>");

        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);

        var unreadable = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.LinkListUnreadable, unreadable.Descriptor);
        Assert.Contains("256 levels deep", unreadable.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_link_list_is_reported_and_kept_unchanged_until_it_is_replaced()
    {
        var source = Store(linkList: "<ISO11783LinkList");
        var result = await TaskDataSet.LoadAsync(source, cancellationToken: Ct);
        var set = result.TaskDataSet;

        var target = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Null(set.LinkList);
        Assert.Equal(IsoXmlDiagnostics.LinkListUnreadable, Assert.Single(result.Diagnostics).Descriptor);
        Assert.Equal(IsoXmlDiagnostics.LinkListUnreadable, Assert.Single(saved.Diagnostics).Descriptor);
        Assert.Equal("<ISO11783LinkList", Text(target, "LINKLIST.XML"));

        set.LinkList = null;
        var cleared = new MemoryTaskDataStore();
        Assert.Empty((await set.SaveAsync(cleared, cancellationToken: Ct)).Diagnostics);
        Assert.DoesNotContain("LINKLIST.XML", cleared.Paths);
    }

    [Fact]
    public void A_link_refers_only_to_element_types_with_an_id_attribute()
    {
        var link = new IsoLink();

        link.Element = new IsoPoint();
        link.Element = Ref.Unresolved<IsoElement>(new IsoId("WKR", 1));
        _ = Assert.Throws<ArgumentException>(() => link.Element = new IsoAllocationStamp());
        _ = Assert.Throws<ArgumentException>(() => link.Element = Ref.Unresolved<IsoElement>(new IsoId("TLG", 1)));
    }

    [Fact]
    public async Task The_link_list_is_not_one_of_the_files()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;

        _ = Assert.Throws<ArgumentException>(() => set.Files.Set("linklist.xml", [1]));
        Assert.False(set.Files.Remove("LINKLIST.XML"));
        Assert.NotNull(set.LinkList);
    }

    [Fact]
    public async Task A_detached_load_keeps_the_link_list_it_has_read()
    {
        var source = Store();
        var size = source.Paths.Where(p => p != "LINKLIST.XML").Sum(p => (long)source.GetFile(p).Length);

        var result = await TaskDataSet.LoadAsync(source, new LoadOptions { Detach = true, MaxSetSize = size + Encoding.UTF8.GetByteCount(LinkList) }, Ct);
        var target = new MemoryTaskDataStore();
        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(Canonical(LinkList), Canonical(Text(target, "LINKLIST.XML")));
    }

    [Fact]
    public async Task Setting_a_link_list_refuses_to_overwrite_a_file_next_to_a_single_xml_file()
    {
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "isoxml-linklist-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "export.xml"), Root + "</ISO11783_TaskData>");
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "LINKLIST.XML"), "other");
            var set = (await TaskDataSet.LoadAsync(System.IO.Path.Combine(folder, "export.xml"), cancellationToken: Ct)).TaskDataSet;

            _ = Assert.Throws<ArgumentException>(() => set.LinkList = new IsoLinkList());
            Assert.Null(set.LinkList);
            Assert.Empty(set.TaskData.AttachedFiles);
        }
        finally
        {
            System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Setting_the_link_list_again_announces_it_under_its_own_name()
    {
        var set = (await TaskDataSet.LoadAsync(Store(linkListName: "LinkList.xml"), cancellationToken: Ct)).TaskDataSet;
        var list = set.LinkList;

        set.LinkList = null;
        set.LinkList = list;
        var target = new MemoryTaskDataStore();
        await set.SaveAsync(target, cancellationToken: Ct);

        Assert.Equal("LinkList.xml", Assert.Single(set.TaskData.AttachedFiles).FileNameWithExtension);
        Assert.Contains("LinkList.xml", target.Paths);
    }

    [Fact]
    public async Task A_version_3_set_writes_its_link_list_as_version_4()
    {
        var set = (await TaskDataSet.LoadAsync(Store(), cancellationToken: Ct)).TaskDataSet;
        set.TaskData.VersionMajor = IsoVersion.V3;

        var target = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(target, cancellationToken: Ct);

        // The AFE and the point ID of the test data are version 4 content of TASKDATA.XML; nothing of the link list is reported.
        Assert.Contains(saved.Diagnostics, d => d.Location.ElementPath == "ISO11783_TaskData/AFE[0]");
        Assert.All(saved.Diagnostics, d => Assert.Equal("TASKDATA.XML", d.Location.FilePath));
        Assert.Equal(Canonical(LinkList), Canonical(Text(target, "LINKLIST.XML")));
    }

    [Fact]
    public void Duplicate_point_ids_are_reported_with_the_id()
    {
        var xml = Root + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="52.1" D="7.1" G="PNT1"/><PNT A="2" C="52.2" D="7.2" G="PNT1"/></PFD></ISO11783_TaskData>""";

        var duplicate = Assert.Single(Serialization.TaskDataXml.Read(xml).Diagnostics);

        Assert.Equal(IsoXmlDiagnostics.DuplicateId, duplicate.Descriptor);
        Assert.Equal(new IsoId("PNT", 1), duplicate.Location.ElementId);
    }

    [Fact]
    public void The_linkable_types_are_the_element_types_with_an_id_attribute()
    {
        var withId = typeof(IsoElement).Assembly.GetTypes()
            .Where(t => t.GetProperties().Any(p => p.PropertyType == typeof(IsoId?)
                && System.Reflection.CustomAttributeExtensions.GetCustomAttribute<Serialization.IsoAttrAttribute>(p) is not null))
            .Select(t => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<Serialization.IsoElementAttribute>(t)!.Code)
            .Where(code => code != "LGP")
            .OrderBy(c => c, StringComparer.Ordinal);

        Assert.Equal(withId, Serialization.LinkTargets.LinkableCodes.OrderBy(c => c, StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_strict_save_that_fails_keeps_the_link_list_length_in_step_with_its_file()
    {
        // The task references a customer the set does not have: an error, so a strict save refuses.
        var length = Encoding.UTF8.GetByteCount(LinkList);
        var taskData = Root
            + $"""<AFE A="LINKLIST.XML" B="2" C="" D="1" F="{length}"/>"""
            + """<PFD A="PFD1" C="North" D="1000"><PNT A="2" C="52.1" D="7.1" G="PNT1"/></PFD>"""
            + """<XFR A="CTR00001" B="1"/><TSK A="TSK1" C="CTR9" G="1"/>"""
            + "</ISO11783_TaskData>";
        var set = (await TaskDataSet.LoadAsync(Store(taskData), cancellationToken: Ct)).TaskDataSet;
        Assert.DoesNotContain((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.FileLengthMismatch);

        await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(() => set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct));

        Assert.DoesNotContain((await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.FileLengthMismatch);
    }

    private static MemoryTaskDataStore Store(string taskData = TaskData, string linkList = LinkList, string linkListName = "LINKLIST.XML")
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(taskData));
        store.SetFile("CTR00001.XML", Encoding.UTF8.GetBytes(Customers));
        store.SetFile(linkListName, Encoding.UTF8.GetBytes(linkList));
        return store;
    }

    private static string Text(MemoryTaskDataStore store, string name) => Encoding.UTF8.GetString(store.GetFile(name));

    private static string Canonical(string xml)
    {
        var doc = XDocument.Parse(xml);
        foreach (var element in doc.Descendants().ToList())
        {
            element.ReplaceAttributes(element.Attributes().OrderBy(a => a.Name.ToString(), StringComparer.Ordinal).ToList());
        }

        return doc.Root!.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }
}
