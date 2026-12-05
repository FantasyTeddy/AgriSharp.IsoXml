using System.Linq;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Required attributes are non-nullable; whether they were present is tracked internally.</summary>
public class RequiredAttributeTests
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    [Fact]
    public void Missing_required_value_reads_as_default_and_is_reported_at_load()
    {
        var result = TaskDataXml.Read(Header + """<CTR A="CTR1" /><TSK A="TSK1" /></ISO11783_TaskData>""");

        Assert.Equal(string.Empty, result.Root.Customers[0].LastName);
        Assert.Equal((IsoTaskStatus)0, result.Root.Tasks[0].Status);
        Assert.Equal(
            ["ISO11783_TaskData/CTR[0]", "ISO11783_TaskData/TSK[0]"],
            result.Diagnostics.Where(d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute).Select(d => d.Location.ElementPath));
    }

    [Fact]
    public void Missing_required_value_stays_missing_on_write()
    {
        var root = TaskDataXml.Read(Header + """<TSK A="TSK1" /></ISO11783_TaskData>""").Root;

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out var diagnostics));

        Assert.Null(output.Root!.Element("TSK")!.Attribute("G"));
        Assert.Equal("ISOX1005", Assert.Single(diagnostics).Code);
    }

    [Fact]
    public void Invalid_required_value_reads_as_default_and_is_written_back()
    {
        var result = TaskDataXml.Read(Header + """<TSK A="TSK1" G="x" /></ISO11783_TaskData>""");

        Assert.Equal((IsoTaskStatus)0, result.Root.Tasks[0].Status);
        Assert.Equal("ISOX1001", Assert.Single(result.Diagnostics).Code);
        var output = XDocument.Parse(TaskDataXml.WriteToString(result.Root, null, out _));
        Assert.Equal("x", (string?)output.Root!.Element("TSK")!.Attribute("G"));
    }

    [Fact]
    public void Setting_a_missing_value_makes_it_present()
    {
        var root = TaskDataXml.Read(Header + """<TSK A="TSK1" /></ISO11783_TaskData>""").Root;
        root.Tasks[0].Status = IsoTaskStatus.Running;

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out var diagnostics));

        Assert.Equal("2", (string?)output.Root!.Element("TSK")!.Attribute("G"));
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Empty_required_string_is_present()
    {
        var root = TaskDataXml.Read(Header + """<CTR A="CTR1" B="" /></ISO11783_TaskData>""").Root;

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out var diagnostics));

        Assert.Equal(string.Empty, (string?)output.Root!.Element("CTR")!.Attribute("B"));
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Required_values_not_set_in_code_are_reported_on_save()
    {
        var root = TestModels.CustomerFarmTask();
        root.Customers.Add(new IsoCustomer { Id = new IsoId("CTR", 2) });   // LastName never set

        TaskDataXml.WriteToString(root, null, out var diagnostics);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("ISOX1005", diagnostic.Code);
        Assert.Contains("CTR.B", diagnostic.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Setting_the_default_value_explicitly_counts_as_present()
    {
        var root = TestModels.CustomerFarmTask();
        root.Customers.Add(new IsoCustomer { Id = new IsoId("CTR", 2), LastName = string.Empty });

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out var diagnostics));

        Assert.Empty(diagnostics);
        Assert.Equal(string.Empty, (string?)output.Root!.Elements("CTR").Last().Attribute("B"));
    }

    [Fact]
    public void DeepClone_keeps_presence()
    {
        var root = TaskDataXml.Read(Header + """<TSK A="TSK1" /></ISO11783_TaskData>""").Root;

        var clone = root.DeepClone();

        TaskDataXml.WriteToString(clone, null, out var diagnostics);
        Assert.Equal("ISOX1005", Assert.Single(diagnostics).Code);
    }
}
