using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>A diagnostic about an element carries that element, also when it has no ID or a duplicate one.</summary>
public class DiagnosticElementTests
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Partfield = """<PFD A="PFD1" C="F" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="47.1" D="8.1" Z="1"/></LSG></PLN></PFD>""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_load_diagnostic_carries_its_element_without_an_ID()
    {
        var result = await LoadAsync(("TASKDATA.XML", Header + Partfield + "</ISO11783_TaskData>"));

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Null(diagnostic.Location.ElementId);
        Assert.Same(result.TaskDataSet.TaskData.Partfields[0].Polygons[0].LineStrings[0].Points[0], diagnostic.Element);
    }

    [Fact]
    public async Task A_duplicate_ID_names_the_second_element()
    {
        var result = await LoadAsync(("TASKDATA.XML", Header + """<CTR A="CTR1" B="A"/><CTR A="CTR1" B="B"/></ISO11783_TaskData>"""));

        var duplicate = Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.DuplicateId);
        Assert.Same(result.TaskDataSet.TaskData.Customers[1], duplicate.Element);
        var validation = await result.TaskDataSet.ValidateAsync(cancellationToken: Ct);
        Assert.Same(result.TaskDataSet.TaskData.Customers[1], Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.DuplicateId).Element);
    }

    [Fact]
    public async Task An_element_of_an_external_file_is_the_one_in_the_model()
    {
        var result = await LoadAsync(
            ("TASKDATA.XML", Header + """<XFR A="TSK00001" B="1"/></ISO11783_TaskData>"""),
            ("TSK00001.XML", """<XFC><TSK A="TSK1" G="1" Z="1"/></XFC>"""));

        var diagnostic = Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.UnknownAttribute);
        Assert.Same(result.TaskDataSet.TaskData.Tasks[0], diagnostic.Element);
    }

    [Fact]
    public async Task The_root_of_an_external_file_is_no_element()
    {
        var result = await LoadAsync(
            ("TASKDATA.XML", Header + """<XFR A="TSK00001" B="1"/></ISO11783_TaskData>"""),
            ("TSK00001.XML", """<XFC Z="1"><TSK A="TSK1" G="1"/><XYZ/></XFC>"""));

        Assert.Equal(["ISOX1003", "ISOX1004"], result.Diagnostics.Select(d => d.Code));
        Assert.All(result.Diagnostics, d => Assert.Null(d.Element));
    }

    [Fact]
    public async Task An_unknown_child_names_the_element_that_holds_it()
    {
        var result = await LoadAsync(("TASKDATA.XML", Header + """<CTR A="CTR1" B="A"><XYZ/></CTR></ISO11783_TaskData>"""));

        Assert.Same(result.TaskDataSet.TaskData.Customers[0], Assert.Single(result.Diagnostics).Element);
    }

    [Fact]
    public async Task A_diagnostic_about_a_file_has_no_element()
    {
        var xml = Header + """<CTR A="CTR1" B="A"/></ISO11783_TaskData>""";

        var result = await LoadAsync(("A/TASKDATA.XML", xml), ("B/TASKDATA.XML", xml));

        Assert.Null(Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.MultipleTaskDataFiles).Element);
    }

    [Fact]
    public async Task A_validation_diagnostic_carries_its_element_and_keeps_it_after_removal()
    {
        var set = (await LoadAsync(("TASKDATA.XML", Header + """<CTR A="CTR1" B="A"/></ISO11783_TaskData>"""))).TaskDataSet;
        var point = new IsoPoint { Latitude = 47.1, Longitude = 8.1 };
        var partfield = new IsoPartfield { Designator = "F", Area = 1 };
        set.TaskData.Partfields.Add(partfield);
        partfield.Polygons.Add(new IsoPolygon { Type = IsoPolygonType.PartfieldBoundary });
        partfield.Polygons[0].LineStrings.Add(new IsoLineString { Type = IsoLineStringType.PolygonExterior });
        partfield.Polygons[0].LineStrings[0].Points.Add(point);

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var missing = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute && d.Element is IsoPoint);
        Assert.Same(point, missing.Element);
        set.TaskData.Partfields.Remove(partfield);
        Assert.Null(partfield.Parent);
        Assert.Same(point, missing.Element);
    }

    [Fact]
    public async Task A_conversion_diagnostic_carries_its_element()
    {
        var set = (await LoadAsync(("TASKDATA.XML", Header + """<TSK A="TSK1" G="5"/></ISO11783_TaskData>"""))).TaskDataSet;

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        Assert.Same(set.TaskData.Tasks[0], Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ValueNotInTargetVersion).Element);
    }

    [Fact]
    public async Task Missing_and_unreadable_values_name_their_element_and_property()
    {
        var result = await LoadAsync(("TASKDATA.XML",
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="x" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
            + """<CTR A="CTR1"/><PFD A="PFD1" C="F" D="1"><PLN A="1"><LSG A="1"><PNT A="2" C="abc" D="8.1"/></LSG></PLN></PFD></ISO11783_TaskData>"""));

        // As working-with-diagnostics.md shows it.
        var marked = result.Diagnostics
            .Where(d => d.Code is "ISOX1001" or "ISOX1005" && d.Element is not null)
            .Select(d =>
            {
                var attribute = (string)d.Arguments[d.Code == "ISOX1001" ? 1 : 0]!;
                var property = attribute.Substring(0, attribute.IndexOf(" (", StringComparison.Ordinal)).Split('.')[1];
                return (d.Element!.GetType().Name, property, d.Code == "ISOX1001" ? (string)d.Arguments[0]! : null);
            });

        Assert.Equal(
            [("IsoTaskData", "VersionMinor", "x"), ("IsoCustomer", "LastName", null), ("IsoPoint", "Latitude", "abc")],
            marked);
    }

    [Fact]
    public async Task A_devices_broken_links_are_picked_from_validation_by_its_tree()
    {
        var set = (await LoadAsync(("TASKDATA.XML", Header
            + """<DVC A="DVC1" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000"><DET A="DET1" B="1" C="1" E="0" F="0"><DOR A="99"/></DET></DVC>"""
            + """<DVC A="DVC2" D="A00084000E2A9B13" F="31303030303031" G="FF656E00000000"><DET A="DET2" B="1" C="1" E="0" F="0"><DOR A="98"/></DET></DVC>"""
            + """<TSK A="TSK1" C="CTR9" G="1"/></ISO11783_TaskData>"""))).TaskDataSet;
        var validation = await set.ValidateAsync(cancellationToken: Ct);
        var device = set.TaskData.Devices[0];

        // As working-with-diagnostics.md shows it.
        var tree = device.GetElementTree();
        var brokenLinks = validation.Diagnostics
            .Where(d => tree.Diagnostics.Any(t => t.Descriptor == d.Descriptor && t.Element == d.Element))
            .ToList();

        var link = Assert.Single(brokenLinks);
        Assert.Equal(IsoXmlDiagnostics.UnresolvedObjectId, link.Descriptor);
        Assert.Same(device.Elements[0].ObjectReferences[0], link.Element);
        Assert.Contains(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.UnresolvedObjectId && d.Element == set.TaskData.Devices[1].Elements[0].ObjectReferences[0]);
        Assert.Contains(validation.Diagnostics, d => d.Descriptor.Category == DiagnosticCategory.Reference && d.Element == set.TaskData.Tasks[0]);
    }

    private static async Task<LoadResult> LoadAsync(params (string Name, string Content)[] files)
    {
        var store = new MemoryTaskDataStore();
        foreach (var (name, content) in files)
        {
            store.SetFile(name, Encoding.UTF8.GetBytes(content));
        }

        return await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
    }
}
