using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>An ID that nothing in the set has or names.</summary>
public class NextIdTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_first_id_of_a_type_is_1()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);

        Assert.Equal(new IsoId("TSK", 1), set.NextId<IsoTask>());
        Assert.Equal(new IsoId("VPN", 1), set.NextId<IsoValuePresentation>());
    }

    [Fact]
    public void The_next_id_is_one_past_the_highest_and_types_do_not_mix()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.Tasks.Add(Task(1));
        set.TaskData.Tasks.Add(Task(7));
        set.TaskData.Tasks.Add(Task(-30));

        Assert.Equal(new IsoId("TSK", 8), set.NextId<IsoTask>());
        Assert.Equal(new IsoId("CTR", 1), set.NextId<IsoCustomer>());
    }

    [Fact]
    public void A_task_controller_takes_negative_ids()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Mics);
        Assert.Equal(new IsoId("TSK", -1), set.NextId<IsoTask>());

        set.TaskData.Tasks.Add(Task(-4));
        set.TaskData.Tasks.Add(Task(12));

        Assert.Equal(new IsoId("TSK", -5), set.NextId<IsoTask>());
    }

    [Fact]
    public void Nothing_is_reserved_until_the_element_is_added()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var first = set.NextId<IsoTask>();

        Assert.Equal(first, set.NextId<IsoTask>());
        set.TaskData.Tasks.Add(new IsoTask { Id = first, Designator = "T", Status = IsoTaskStatus.Planned });
        Assert.Equal(new IsoId("TSK", 2), set.NextId<IsoTask>());
    }

    [Fact]
    public void An_id_a_reference_names_is_taken_even_without_its_element()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = Task(1);
        task.Customer = Ref.Unresolved<IsoCustomer>(new IsoId("CTR", 9));
        set.TaskData.Tasks.Add(task);

        Assert.Equal(new IsoId("CTR", 10), set.NextId<IsoCustomer>());
    }

    [Fact]
    public void Nested_elements_count()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var device = new IsoDevice { Id = new IsoId("DVC", 1) };
        device.Elements.Add(new IsoDeviceElement { Id = new IsoId("DET", 5) });
        set.TaskData.Devices.Add(device);

        Assert.Equal(new IsoId("DET", 6), set.NextId<IsoDeviceElement>());
    }

    [Fact]
    public async Task External_files_and_the_link_list_count()
    {
        const string root =
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            root + """<AFE A="LINKLIST.XML" B="2" C="" D="1"/><XFR A="CTR00001" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("CTR00001.XML", Encoding.UTF8.GetBytes("""<XFC><CTR A="CTR3" B="Miller"/></XFC>"""));
        store.SetFile("LINKLIST.XML", Encoding.UTF8.GetBytes(
            """<ISO11783LinkList VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
            + """<LGP A="LGP4" B="1"><LNK A="CTR2" B="{c4a92dc2-1e83-4e82-ab0b-8c108ba733af}"/><LNK A="FRM12" B="{2456b36f-0ade-43d3-a1c1-3fcedcbe98c6}"/></LGP>"""
            + "</ISO11783LinkList>"));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        Assert.Equal(new IsoId("CTR", 4), set.NextId<IsoCustomer>());
        Assert.Equal(new IsoId("FRM", 13), set.NextId<IsoFarm>());
        Assert.Equal(new IsoId("LGP", 5), set.NextId<IsoLinkGroup>());
    }

    [Theory]
    [InlineData(IsoDataTransferOrigin.Fmis, 99_999_999_999)]
    [InlineData(IsoDataTransferOrigin.Mics, -9_999_999_999)]
    public void After_the_furthest_number_there_is_no_next_id(IsoDataTransferOrigin origin, long furthest)
    {
        var set = new TaskDataSet(IsoVersion.V4, origin);
        set.TaskData.Tasks.Add(Task(furthest));

        _ = Assert.Throws<InvalidOperationException>(() => set.NextId<IsoTask>());
    }

    [Fact]
    public void A_removed_element_that_is_still_referred_to_keeps_its_id_taken()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var customer = new IsoCustomer { Id = new IsoId("CTR", 4), LastName = "Miller" };
        set.TaskData.Customers.Add(customer);
        var task = Task(1);
        task.Customer = customer;
        set.TaskData.Tasks.Add(task);

        _ = set.TaskData.Customers.Remove(customer);

        Assert.Equal(new IsoId("CTR", 5), set.NextId<IsoCustomer>());
    }

    [Fact]
    public void An_unknown_origin_takes_positive_ids()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        set.TaskData.DataTransferOrigin = (IsoDataTransferOrigin)3;

        Assert.Equal(new IsoId("TSK", 1), set.NextId<IsoTask>());
    }

    private static IsoTask Task(long number) =>
        new() { Id = new IsoId("TSK", number), Designator = "T", Status = IsoTaskStatus.Planned };
}
