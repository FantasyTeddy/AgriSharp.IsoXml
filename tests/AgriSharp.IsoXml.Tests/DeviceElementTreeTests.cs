using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Tests;

/// <summary>The element tree of a device.</summary>
public sealed class DeviceElementTreeTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="2">""";

    // A sprayer: device element 1, boom 2 under it, sections 3 and 4 under the boom, a tank 5 under the device.
    private const string Sprayer =
        """
        <DVC A="DVC1" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
          <DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"><DOR A="10"/><DOR A="20"/></DET>
          <DET A="DET2" B="2" C="2" D="Boom" E="1" F="1"><DOR A="11"/></DET>
          <DET A="DET3" B="3" C="4" D="Section 1" E="2" F="2"><DOR A="12"/></DET>
          <DET A="DET4" B="4" C="4" D="Section 2" E="3" F="2"><DOR A="12"/></DET>
          <DET A="DET5" B="5" C="3" D="Tank" E="4" F="1"/>
          <DPT A="20" B="0043" C="24000" E="30"/>
          <DPD A="10" B="0074" C="1" D="16" F="30"/>
          <DPD A="11" B="0001" C="2" D="8"/>
          <DPD A="12" B="00A1" C="0" D="8"/>
          <DVP A="30" B="0" C="0.001" D="1" E="m"/>
        </DVC>
        """;

    [Fact]
    public void Elements_form_a_tree_by_parent_object_id()
    {
        var tree = Device(Sprayer).GetElementTree();

        Assert.Empty(tree.Diagnostics);
        var device = Assert.Single(tree.Roots);
        Assert.Equal("Sprayer", device.Element.Designator);
        Assert.Null(device.Parent);
        Assert.Equal(["Boom", "Tank"], device.Children.Select(n => n.Element.Designator));
        var boom = device.Children[0];
        Assert.Same(device, boom.Parent);
        Assert.Equal(["Section 1", "Section 2"], boom.Children.Select(n => n.Element.Designator));
        Assert.Equal([1, 2, 3, 4, 5], tree.Elements.Select(n => (int)n.Element.ObjectId));
    }

    [Fact]
    public void Object_references_link_process_data_and_properties_with_their_presentation()
    {
        var tree = Device(Sprayer).GetElementTree();

        var device = tree.Roots[0];
        var total = Assert.Single(device.ProcessData);
        Assert.Equal(new IsoDdi(0x0074), total.ProcessData.Ddi);
        Assert.Equal("m", total.ValuePresentation!.UnitDesignator);
        var width = Assert.Single(device.Properties);
        Assert.Equal(24000, width.Property.Value);
        Assert.Same(total.ValuePresentation, width.ValuePresentation);
        Assert.Null(device.Children[0].ProcessData[0].ValuePresentation);

        // Two sections share one process data.
        Assert.Same(tree.FindElement(3)!.ProcessData[0].ProcessData, tree.FindElement(4)!.ProcessData[0].ProcessData);
    }

    [Fact]
    public void Elements_are_found_by_object_id_and_by_element()
    {
        var dvc = Device(Sprayer);
        var tree = dvc.GetElementTree();

        Assert.Equal("Tank", tree.FindElement(5)!.Element.Designator);
        Assert.Null(tree.FindElement(10));                  // a process data, not an element
        Assert.Null(tree.FindElement(99));
        Assert.Same(tree.FindElement(2), tree.FindElement(dvc.Elements[1]));
        Assert.Null(tree.FindElement(new IsoDeviceElement()));
        Assert.Same(dvc, tree.Device);
    }

    [Fact]
    public void The_tree_is_a_snapshot()
    {
        var dvc = Device(Sprayer);
        var tree = dvc.GetElementTree();

        dvc.Elements[4].ParentObjectId = 2;

        Assert.Equal(["Boom", "Tank"], tree.Roots[0].Children.Select(n => n.Element.Designator));
        Assert.Equal(3, dvc.GetElementTree().FindElement(2)!.Children.Count);
    }

    [Fact]
    public void Broken_references_are_reported_and_left_out()
    {
        var xml = Sprayer.With("<DOR A=\"20\"/>", "<DOR A=\"20\"/><DOR A=\"40\"/><DOR A=\"2\"/>").With("F=\"30\"/>", "F=\"20\"/>").With("C=\"24000\" E=\"30\"", "C=\"24000\" E=\"31\"");
        var tree = Device(xml).GetElementTree();

        Assert.Equal(
            [
                "ISO11783_TaskData/DVC[0]/DPT[0] [-]: ISOX2007",
                "ISO11783_TaskData/DVC[0]/DPD[0] [-]: ISOX2008",
                "ISO11783_TaskData/DVC[0]/DET[0]/DOR[2] [-]: ISOX2007",
                "ISO11783_TaskData/DVC[0]/DET[0]/DOR[3] [-]: ISOX2008",
            ],
            tree.Diagnostics.Select(Summary));
        Assert.Equal("IsoDeviceProcessData.ValuePresentationObjectId (DPD.F) references object ID 20, which in DVC DVC1 is a DPT, not a DVP", tree.Diagnostics[1].Message);
        Assert.Equal("IsoDeviceObjectReference.ObjectId (DOR.A) references object ID 40, which does not exist in DVC DVC1", tree.Diagnostics[2].Message);
        Assert.Equal("IsoDeviceObjectReference.ObjectId (DOR.A) references object ID 2, which in DVC DVC1 is a DET, not a DPD/DPT", tree.Diagnostics[3].Message);
        Assert.Single(tree.Roots[0].ProcessData);
        Assert.Null(tree.Roots[0].ProcessData[0].ValuePresentation);
        Assert.Null(tree.Roots[0].Properties[0].ValuePresentation);
    }

    [Fact]
    public void Elements_with_an_unknown_parent_become_roots()
    {
        var xml = Sprayer.With("D=\"Tank\" E=\"4\" F=\"1\"", "D=\"Tank\" E=\"4\" F=\"77\"").With("D=\"Section 2\" E=\"3\" F=\"2\"", "D=\"Section 2\" E=\"3\" F=\"30\"");
        var tree = Device(xml).GetElementTree();

        Assert.Equal(["Sprayer", "Section 2", "Tank"], tree.Roots.Select(n => n.Element.Designator));
        Assert.Equal(["ISOX2008", "ISOX2007"], tree.Diagnostics.Select(p => p.Code));
        Assert.Equal("IsoDeviceElement.ParentObjectId (DET.F) references object ID 30, which in DVC DVC1 is a DVP, not a DET", tree.Diagnostics[0].Message);
    }

    [Fact]
    public void A_cycle_of_parents_is_cut_at_its_first_element()
    {
        // Boom (2) and section 1 (3) name each other as parent; section 2 (4) hangs from the boom; the tank names itself.
        var xml = Sprayer.With("D=\"Boom\" E=\"1\" F=\"1\"", "D=\"Boom\" E=\"1\" F=\"3\"").With("D=\"Tank\" E=\"4\" F=\"1\"", "D=\"Tank\" E=\"4\" F=\"5\"");
        var tree = Device(xml).GetElementTree();

        Assert.Equal(["Sprayer", "Boom", "Tank"], tree.Roots.Select(n => n.Element.Designator));
        Assert.Equal(["Section 1", "Section 2"], tree.Roots[1].Children.Select(n => n.Element.Designator));
        Assert.Empty(tree.Roots[0].Children);
        Assert.Empty(tree.Roots[2].Children);
        Assert.Equal(["ISOX2010", "ISOX2010"], tree.Diagnostics.Select(p => p.Code));
        Assert.StartsWith("DET DET2 closes a cycle of parent object IDs in DVC DVC1", tree.Diagnostics[0].Message, System.StringComparison.Ordinal);
        Assert.Equal(5, tree.Elements.Count);
    }

    [Fact]
    public void Duplicate_object_ids_are_reported_and_resolve_to_the_first_object()
    {
        // The value presentation reuses the boom's object ID 2.
        var xml = Sprayer.With("<DVP A=\"30\"", "<DVP A=\"2\"");
        var tree = Device(xml).GetElementTree();

        Assert.Equal(["ISOX2009", "ISOX2007", "ISOX2007"], tree.Diagnostics.Select(p => p.Code));
        Assert.Equal("The object ID 2 is used more than once in DVC DVC1; references resolve to the first object", tree.Diagnostics[0].Message);
        Assert.Equal("Boom", tree.FindElement(2)!.Element.Designator);
    }

    [Fact]
    public void Objects_without_a_valid_object_id_take_no_part_in_the_links()
    {
        // Elements without object ID, an invalid parent, a process data without object ID and a reference to 0.
        var xml = Sprayer.With(
            "<DET A=\"DET5\" B=\"5\"", "<DET A=\"DET5\"",
            "<DET A=\"DET4\" B=\"4\"", "<DET A=\"DET4\" B=\"x\"",
            "E=\"1\" F=\"1\"", "E=\"1\" F=\"-1\"",
            "<DPD A=\"12\"", "<DPD",
            "<DOR A=\"11\"/>", "<DOR A=\"0\"/>");
        var tree = Device(xml).GetElementTree();

        Assert.DoesNotContain(tree.Diagnostics, p => p.Code == "ISOX2009");
        Assert.Equal(["Sprayer", "Boom"], tree.Roots.Select(n => n.Element.Designator));
        Assert.Empty(tree.FindElement(2)!.ProcessData);
        Assert.Empty(tree.FindElement(3)!.ProcessData);
        Assert.Equal(["ISOX2007", "ISOX2007"], tree.Diagnostics.Select(p => p.Code));   // DOR 12 twice; DOR 0 is out of range (ISOX1010)
    }

    [Fact]
    public void A_presentation_link_is_checked_even_if_no_element_references_its_owner()
    {
        var xml = Sprayer.With("<DPD A=\"12\" B=\"00A1\" C=\"0\" D=\"8\"/>", "<DPD A=\"12\" B=\"00A1\" C=\"0\" D=\"8\"/><DPD A=\"13\" B=\"00A1\" C=\"0\" D=\"8\" F=\"99\"/>");
        var tree = Device(xml).GetElementTree();

        Assert.Equal("ISO11783_TaskData/DVC[0]/DPD[3] [-]: ISOX2007", Summary(Assert.Single(tree.Diagnostics)));
    }

    [Fact]
    public void The_lists_of_the_tree_cannot_be_changed()
    {
        var tree = Device(Sprayer).GetElementTree();

        Assert.IsNotType<System.Collections.Generic.List<DeviceElementNode>>(tree.Roots, exactMatch: false);
        Assert.IsNotType<System.Collections.Generic.List<DeviceElementNode>>(tree.Elements, exactMatch: false);
        Assert.IsNotType<System.Collections.Generic.List<Diagnostic>>(tree.Diagnostics, exactMatch: false);
        Assert.IsNotType<System.Collections.Generic.List<DeviceElementNode>>(tree.Roots[0].Children, exactMatch: false);
        Assert.IsNotType<System.Collections.Generic.List<DeviceProcessDataNode>>(tree.Roots[0].ProcessData, exactMatch: false);
        Assert.IsNotType<System.Collections.Generic.List<DevicePropertyNode>>(tree.Roots[0].Properties, exactMatch: false);
        _ = Assert.Throws<System.ArgumentNullException>(() => tree.FindElement(null!));
    }

    [Fact]
    public void Elements_are_found_by_id_and_their_data_by_ddi()
    {
        var tree = Device(Sprayer).GetElementTree();

        var device = tree.FindElement(IsoId.Parse("DET1"))!;
        Assert.Same(tree.Roots[0], device);
        Assert.Null(tree.FindElement(IsoId.Parse("DET9")));
        Assert.Equal(new IsoDdi(0x0074), device.FindProcessData(new IsoDdi(0x0074))!.ProcessData.Ddi);
        Assert.Null(device.FindProcessData(new IsoDdi(0x0043)));         // a property, not process data
        Assert.Equal(24000, device.FindProperty(new IsoDdi(0x0043))!.Property.Value);
        Assert.Null(device.FindProperty(new IsoDdi(0x0074)));
    }

    [Fact]
    public void The_first_element_with_an_id_and_the_first_data_with_a_ddi_are_found()
    {
        var xml = Sprayer.With(
            """<DET A="DET5" B="5" """, """<DET A="DET1" B="5" """,
            """<DOR A="10"/><DOR A="20"/>""", """<DOR A="12"/><DOR A="10"/><DOR A="11"/>""",
            """<DPD A="11" B="0001" """, """<DPD A="11" B="0074" """);

        var tree = Device(xml).GetElementTree();

        Assert.Equal("Sprayer", tree.FindElement(IsoId.Parse("DET1"))!.Element.Designator);
        Assert.Equal(10, tree.Roots[0].FindProcessData(new IsoDdi(0x0074))!.ProcessData.ObjectId);
    }

    [Fact]
    public void Process_data_without_a_valid_ddi_is_not_found()
    {
        var tree = Device(Sprayer.With("""<DPD A="12" B="00A1" """, """<DPD A="12" B="XYZ" """)).GetElementTree();

        var section = tree.FindElement(3)!;
        Assert.Single(section.ProcessData);
        Assert.Null(section.FindProcessData(default));
    }

    [Fact]
    public void A_timelog_value_is_traced_to_its_presentation()
    {
        var value = new TimeLogs.TimeLogValueDefinition(new IsoDdi(0x0074), IsoId.Parse("DET1"));
        var tree = Device(Sprayer).GetElementTree();

        var data = tree.FindElement(value.DeviceElementId!.Value)!.FindProcessData(value.Ddi!.Value)!;

        Assert.Equal(12.345, data.ValuePresentation!.GetDisplayValue(12345)!.Value, 9);
        Assert.Equal("m", data.ValuePresentation.UnitDesignator);
    }

    [Fact]
    public void A_display_value_is_the_raw_value_plus_offset_times_scale()
    {
        Assert.Equal(-2.5, new IsoDeviceValuePresentation { Offset = -10, Scale = 0.5 }.GetDisplayValue(5));
        Assert.Null(new IsoDeviceValuePresentation { Offset = 0 }.GetDisplayValue(5));
        Assert.Null(new IsoDeviceValuePresentation { Scale = 0.5 }.GetDisplayValue(5));
        Assert.Null(new IsoDeviceValuePresentation { Offset = 0, Scale = 0 }.GetDisplayValue(5));
    }

    [Fact]
    public void An_empty_device_has_an_empty_tree()
    {
        var tree = new IsoDevice().GetElementTree();

        Assert.Empty(tree.Roots);
        Assert.Empty(tree.Elements);
        Assert.Empty(tree.Diagnostics);
    }

    [Fact]
    public async Task Loading_validation_and_saving_report_broken_links_where_the_device_lies()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(Root + "<XFR A=\"DVC00001\" B=\"1\"/></ISO11783_TaskData>"));
        store.SetFile("TASKDATA/DVC00001.XML", Encoding.UTF8.GetBytes("<XFC>" + Sprayer.With("F=\"30\"/>", "F=\"99\"/>") + "</XFC>"));

        var load = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);
        var set = load.TaskDataSet;
        var validation = await set.ValidateAsync(cancellationToken: TestContext.Current.CancellationToken);
        var save = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: TestContext.Current.CancellationToken);

        var expected = new DiagnosticLocation("TASKDATA/DVC00001.XML", ElementPath: "XFC/DVC[0]/DPD[0]");
        Assert.Equal(expected, Assert.Single(load.Diagnostics, d => d.Code == "ISOX2007").Location);
        Assert.Equal(expected, Assert.Single(validation.Diagnostics, d => d.Code == "ISOX2007").Location);
        Assert.Equal(expected with { FilePath = "DVC00001.XML" }, Assert.Single(save.Diagnostics, d => d.Code == "ISOX2007").Location);
        Assert.Same(set.TaskData.Devices[0].ProcessData[0], validation.Diagnostics.Single(d => d.Code == "ISOX2007").Element);

        // The tree of the device alone has no set to ask, so its path starts at the task data.
        Assert.Equal("ISO11783_TaskData/DVC[0]/DPD[0]", Assert.Single(set.TaskData.Devices[0].GetElementTree().Diagnostics).Location.ElementPath);
        _ = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => set.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, TestContext.Current.CancellationToken));
        _ = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => TaskDataSet.LoadAsync(store, new LoadOptions { Strict = true }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_merging_save_reports_a_broken_link_in_TASKDATA_XML_with_the_element_ID()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + "<XFR A=\"DVC00001\" B=\"1\"/></ISO11783_TaskData>"));
        store.SetFile("DVC00001.XML", Encoding.UTF8.GetBytes("<XFC>" + Sprayer.With("D=\"Tank\" E=\"4\" F=\"1\"", "D=\"Tank\" E=\"4\" F=\"77\"") + "</XFC>"));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken)).TaskDataSet;

        var save = await set.SaveAsync(
            new MemoryTaskDataStore(), new SaveOptions { ExternalFiles = ExternalFilesMode.Merge }, TestContext.Current.CancellationToken);

        Assert.Equal(
            new DiagnosticLocation("TASKDATA.XML", ElementPath: "ISO11783_TaskData/DVC[0]/DET[4]", ElementId: IsoId.Parse("DET5")),
            Assert.Single(save.Diagnostics, d => d.Code == "ISOX2007").Location);
    }

    [Theory]
    [InlineData("F=\"30\"/>", "F=\"65535\"/>")]
    [InlineData("<DOR A=\"11\"/>", "<DOR A=\"0\"/>")]
    [InlineData("D=\"Tank\" E=\"4\" F=\"1\"", "D=\"Tank\" E=\"4\" F=\"65535\"")]
    public async Task An_object_ID_out_of_range_is_reported_once_and_links_nothing(string from, string to)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + Sprayer.With(from, to) + "</ISO11783_TaskData>"));

        var load = await TaskDataSet.LoadAsync(store, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["ISOX1010"], load.Diagnostics.Select(d => d.Code));
        Assert.Empty(load.TaskDataSet.TaskData.Devices[0].GetElementTree().Diagnostics);
    }

    [Fact]
    public void A_logged_value_comes_from_the_elements_process_data_with_its_presentation()
    {
        var source = TaskData(Sprayer).FindLoggedSource(Logged(0x0074, "DET1"));

        Assert.NotNull(source);
        Assert.Equal(1, (int)source.Element.Element.ObjectId);
        Assert.Contains(source.Element, source.Tree.Elements);
        Assert.Equal(new IsoDdi(0x0074), source.ProcessData!.ProcessData.Ddi);
        Assert.Null(source.Property);
        Assert.Equal("m", source.ValuePresentation!.UnitDesignator);
    }

    [Fact]
    public void Without_process_data_a_logged_value_falls_back_to_a_property()
    {
        var source = TaskData(Sprayer).FindLoggedSource(Logged(0x0043, "DET1"));

        Assert.NotNull(source);
        Assert.Null(source.ProcessData);
        Assert.Equal(new IsoDdi(0x0043), source.Property!.Property.Ddi);
        Assert.Equal("m", source.ValuePresentation!.UnitDesignator);
    }

    [Fact]
    public void Process_data_without_a_presentation_does_not_take_the_presentation_of_a_property()
    {
        const string device =
            """
            <DVC A="DVC1" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
              <DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"><DOR A="10"/><DOR A="20"/></DET>
              <DPT A="20" B="0001" C="5" E="30"/>
              <DPD A="10" B="0001" C="1" D="8"/>
              <DVP A="30" B="0" C="0.001" D="1" E="l"/>
            </DVC>
            """;

        var source = TaskData(device).FindLoggedSource(Logged(0x0001, "DET1"));

        Assert.NotNull(source!.ProcessData);
        Assert.Null(source.Property);
        Assert.Null(source.ValuePresentation);
    }

    [Fact]
    public void A_known_element_without_the_ddi_gives_a_source_with_neither()
    {
        var source = TaskData(Sprayer).FindLoggedSource(Logged(0x0074, "DET5"));

        Assert.Equal("Tank", source!.Element.Element.Designator);
        Assert.Null(source.ProcessData);
        Assert.Null(source.Property);
        Assert.Null(source.ValuePresentation);
    }

    [Fact]
    public void An_unknown_element_or_a_pgn_value_has_no_source()
    {
        var taskData = TaskData(Sprayer);

        Assert.Null(taskData.FindLoggedSource(Logged(0x0074, "DET9")));
        Assert.Null(taskData.FindLoggedSource(new TimeLogValueDefinition(new IsoDdi(0xDFFF), IsoId.Parse("DET1")) { Pgn = 61184, PgnStartBit = 0, PgnStopBit = 15 }));
        _ = Assert.Throws<ArgumentNullException>(() => taskData.FindLoggedSource(null!));
    }

    [Fact]
    public void A_logged_value_is_found_in_the_device_that_has_its_element_and_the_first_with_a_duplicate_id()
    {
        const string other =
            """
            <DVC A="DVC2" D="A00084000E2A9B13" F="31303030303031" G="FF656E00000000">
              <DET A="DET7" B="1" C="1" D="Spreader" E="0" F="0"/>
              <DET A="DET5" B="2" C="3" D="Hopper" E="1" F="1"/>
            </DVC>
            """;
        var taskData = TaskData(Sprayer + other);

        Assert.Equal("Spreader", taskData.FindLoggedSource(Logged(0x0074, "DET7"))!.Element.Element.Designator);
        var duplicate = taskData.FindLoggedSource(Logged(0x0074, "DET5"))!;
        Assert.Equal("Tank", duplicate.Element.Element.Designator);
        Assert.Same(taskData.Devices[0], duplicate.Tree.Device);
    }

    private static TimeLogValueDefinition Logged(ushort ddi, string element) => new(new IsoDdi(ddi), IsoId.Parse(element));

    private static IsoTaskData TaskData(string dvc) => TaskDataXml.Read(Root + dvc + "</ISO11783_TaskData>").Root;

    private static IsoDevice Device(string dvc) => TaskDataXml.Read(Root + dvc + "</ISO11783_TaskData>").Root.Devices[0];

    private static string Summary(Diagnostic d) =>
        d.Location.ElementPath + " [" + (d.Location.ElementId?.ToString() ?? "-") + "]: " + d.Code;
}
