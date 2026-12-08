using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>The diagnostics of loading carry the ID of their element, as those of validation do.</summary>
public class LoadDiagnosticLocationTests
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_diagnostic_of_an_element_carries_its_ID()
    {
        var result = TaskDataXml.Read(Header + """<CTR A="CTR2" B="Smith" Z="1"/></ISO11783_TaskData>""");

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(new DiagnosticLocation(null, 1, 148, "ISO11783_TaskData/CTR[0]", IsoId.Parse("CTR2")), diagnostic.Location);
    }

    [Fact]
    public void The_ID_is_added_when_attributes_before_it_were_reported()
    {
        var result = TaskDataXml.Read(Header + """<TSK G="x" Z="1" A="TSK1"/></ISO11783_TaskData>""");

        Assert.Equal(["ISOX1001", "ISOX1003"], result.Diagnostics.Select(d => d.Code));
        Assert.All(result.Diagnostics, d => Assert.Equal(IsoId.Parse("TSK1"), d.Location.ElementId));
    }

    [Fact]
    public void Diagnostics_of_children_carry_the_IDs_of_the_children()
    {
        var result = TaskDataXml.Read(
            Header + """<DVC A="DVC1" D="A00084000E2A9B12" F="3130303030303030" G="FF656E00000000" Z="1"><DET A="DET1" B="1" C="1" E="0" Z="1"/><XYZ/></DVC></ISO11783_TaskData>""");

        Assert.Equal(
            ["ISO11783_TaskData/DVC[0] [DVC1]: ISOX1003", "ISO11783_TaskData/DVC[0]/DET[0] [DET1]: ISOX1003", "ISO11783_TaskData/DVC[0] [DVC1]: ISOX1004"],
            result.Diagnostics.Where(d => d.Code != "ISOX1005").Select(d => d.Location.ElementPath + " [" + d.Location.ElementId + "]: " + d.Code));
    }

    [Fact]
    public void An_element_without_a_readable_ID_gets_none()
    {
        var result = TaskDataXml.Read(Header + """<CTR A="X" B="Smith"/><TSK G="1" Z="1"/></ISO11783_TaskData>""");

        Assert.NotEmpty(result.Diagnostics);
        Assert.All(result.Diagnostics, d => Assert.Null(d.Location.ElementId));
    }

    [Fact]
    public async Task A_diagnostic_repeated_by_validation_has_the_same_path_and_ID()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Header + """<CTR A="CTR2"/></ISO11783_TaskData>"""));

        var load = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var validation = await load.TaskDataSet.ValidateAsync(cancellationToken: Ct);

        var loaded = Assert.Single(load.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute).Location;
        var validated = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute).Location;
        Assert.Equal((loaded.ElementPath, loaded.ElementId), (validated.ElementPath, validated.ElementId));
        Assert.Equal(IsoId.Parse("CTR2"), loaded.ElementId);
        Assert.Same(load.TaskDataSet.TaskData.Customers[0], load.TaskDataSet.TaskData.Find(loaded.ElementId!.Value));
    }
}
