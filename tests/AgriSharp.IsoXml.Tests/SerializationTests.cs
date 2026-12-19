using System.Linq;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests;

public class SerializationTests
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="ISO11783_TaskFile_V4-3.xsd">""";

    // Mixed child order, proprietary attribute and element, a non-canonical number,
    // an undefined enum value and an invalid number.
    private const string Messy =
        Header + """
          <CTR A="CTR1" B="Miller" />
          <TSK A="TSK1" B="Spring" C="CTR1" D="FRM1" G="1" H="007" />
          <FRM A="FRM1" B="Hillside" I="CTR1" VendorX="secret" />
          <VND Data="proprietary"><Inner Value="1" /></VND>
          <TSK A="TSK2" G="9" I="abc" />
        </ISO11783_TaskData>
        """;

    [Fact]
    public void Reads_typed_values_and_resolves_references()
    {
        var root = TaskDataXml.Read(Messy).Root;

        Assert.Equal(IsoVersion.V4, root.VersionMajor);
        Assert.Equal(IsoDataTransferOrigin.Fmis, root.DataTransferOrigin);
        var task = root.Tasks[0];
        Assert.Equal(new IsoId("TSK", 1), task.Id);
        Assert.Equal(IsoTaskStatus.Planned, task.Status);
        Assert.Equal((byte)7, task.DefaultTreatmentZoneCode);
        Assert.Same(root.Customers[0], task.Customer!.Target);
        Assert.Same(root.Farms[0], task.Farm!.Target);
        Assert.Same(root, task.Parent);
    }

    [Fact]
    public void Reports_problems_found_while_reading()
    {
        var diagnostics = TaskDataXml.Read(Messy).Diagnostics;

        Assert.Equal(
            ["ISOX1001", "ISOX1002", "ISOX1003", "ISOX1004"],
            diagnostics.Select(d => d.Code).OrderBy(c => c, System.StringComparer.Ordinal));
        var invalid = diagnostics.Single(d => d.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue);
        Assert.Equal("ISO11783_TaskData/TSK[1]", invalid.Location.ElementPath);
        Assert.Equal(5, invalid.Location.Line);   // the header and the first CTR share line 1
    }

    [Fact]
    public void Invalid_and_undefined_values_are_kept()
    {
        var task = TaskDataXml.Read(Messy).Root.Tasks[1];

        Assert.Null(task.PositionLostTreatmentZoneCode);   // "abc" is not a number
        Assert.Equal((IsoTaskStatus)9, task.Status);         // undefined, but kept
    }

    [Fact]
    public void Preserve_writes_back_the_input()
    {
        var root = TaskDataXml.Read(Messy).Root;

        var output = TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Equal(Canonical(Messy), Canonical(output));
        // TSK.I "abc" and TSK.G 9 are kept, and reported again as they are written.
        Assert.Equal(
            [IsoXmlDiagnostics.InvalidAttributeValue, IsoXmlDiagnostics.UndefinedEnumValue],
            diagnostics.Select(d => d.Descriptor));
    }

    [Fact]
    public void Normalize_uses_canonical_order_and_formatting_but_keeps_data()
    {
        var root = TaskDataXml.Read(Messy).Root;

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, new XmlWriteOptions(Normalize: true), out _));

        Assert.Equal(["CTR", "FRM", "TSK", "TSK", "VND"], output.Root!.Elements().Select(e => e.Name.LocalName));
        var tasks = output.Root.Elements("TSK").ToList();
        Assert.Equal("7", (string?)tasks[0].Attribute("H"));
        Assert.Equal("abc", (string?)tasks[1].Attribute("I"));
        Assert.Equal("9", (string?)tasks[1].Attribute("G"));
    }

    [Fact]
    public void DropUnknownContent_removes_proprietary_data()
    {
        var root = TaskDataXml.Read(Messy).Root;

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, new XmlWriteOptions(DropUnknownContent: true), out _));

        Assert.Null(output.Root!.Element("VND"));
        Assert.Null(output.Root.Element("FRM")!.Attribute("VendorX"));
    }

    [Fact]
    public void Changed_values_are_written_in_canonical_form()
    {
        var root = TaskDataXml.Read(Messy).Root;
        root.Tasks[0].DefaultTreatmentZoneCode = 7;   // same value, but set explicitly

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out _));

        Assert.Equal("7", (string?)output.Root!.Element("TSK")!.Attribute("H"));
    }

    [Fact]
    public void References_follow_the_target_id()
    {
        var root = TaskDataXml.Read(Messy).Root;
        root.Customers[0].Id = new IsoId("CTR", -5);

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out _));

        Assert.Equal("CTR-5", (string?)output.Root!.Element("TSK")!.Attribute("C"));
        Assert.Equal("CTR-5", (string?)output.Root.Element("FRM")!.Attribute("I"));
    }

    [Fact]
    public void Preserve_respects_reordering_within_a_list()
    {
        var root = TaskDataXml.Read(Messy).Root;
        var first = root.Tasks[0];
        root.Tasks.RemoveAt(0);
        root.Tasks.Add(first);

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out _));

        // Slots stay where they were (CTR, TSK, FRM, VND, TSK); the tasks fill them in their new order.
        Assert.Equal(["CTR", "TSK", "FRM", "VND", "TSK"], output.Root!.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(["TSK2", "TSK1"], output.Root.Elements("TSK").Select(e => (string?)e.Attribute("A")));
    }

    [Fact]
    public void New_children_are_appended()
    {
        var root = TaskDataXml.Read(Messy).Root;
        root.Customers.Add(new IsoCustomer { Id = new IsoId("CTR", 2), LastName = "New" });

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out _));

        Assert.Equal(["CTR", "TSK", "FRM", "VND", "TSK", "CTR"], output.Root!.Elements().Select(e => e.Name.LocalName));
    }

    [Fact]
    public void Unresolved_reference_is_reported_and_kept()
    {
        var result = TaskDataXml.Read(Header + """<TSK A="TSK1" C="CTR09" G="1" /></ISO11783_TaskData>""");

        var task = result.Root.Tasks[0];
        Assert.False(task.Customer!.IsResolved);
        Assert.Equal(new IsoId("CTR", 9), task.Customer.Id);
        Assert.Equal("ISOX2001", Assert.Single(result.Diagnostics).Code);
        var output = XDocument.Parse(TaskDataXml.WriteToString(result.Root, null, out _));
        Assert.Equal("CTR09", (string?)output.Root!.Element("TSK")!.Attribute("C"));
    }

    [Fact]
    public void Reference_to_wrong_element_type_is_reported()
    {
        var result = TaskDataXml.Read(Header + """<FRM A="FRM1" B="F" /><TSK A="TSK1" C="FRM1" G="1" /></ISO11783_TaskData>""");

        Assert.False(result.Root.Tasks[0].Customer!.IsResolved);
        Assert.Equal("ISOX2003", Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public void Duplicate_ids_are_reported()
    {
        var result = TaskDataXml.Read(Header + """<CTR A="CTR1" B="A" /><CTR A="CTR1" B="B" /></ISO11783_TaskData>""");

        Assert.Equal("ISOX2002", Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public void Writing_version_3_reports_version_4_content()
    {
        var root = TestModels.CustomerFarmTask();
        root.VersionMajor = IsoVersion.V3;
        root.Language = "en";
        root.Tasks[0].Status = IsoTaskStatus.Template;

        TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Equal(2, diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion));
    }

    [Fact]
    public void Missing_ids_are_reported_on_write()
    {
        var root = TestModels.CustomerFarmTask();
        root.Customers[0].Id = null;

        TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Equal(
            ["ISOX1005", "ISOX2004", "ISOX2004"],
            diagnostics.Select(d => d.Code).OrderBy(c => c, System.StringComparer.Ordinal));
    }

    [Fact]
    public void Model_built_in_code_round_trips()
    {
        var original = TestModels.CustomerFarmTask();

        var xml = TaskDataXml.WriteToString(original, null, out var writeDiagnostics);
        var result = TaskDataXml.Read(xml);

        Assert.Empty(writeDiagnostics);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(Canonical(xml), Canonical(TaskDataXml.WriteToString(result.Root, null, out _)));
        Assert.Same(result.Root.Customers[0], result.Root.Tasks[0].Customer!.Target);
    }

    [Theory]
    [InlineData("<ISO11783_TaskData><CTR></ISO11783_TaskData>")]
    [InlineData("<!DOCTYPE x [<!ENTITY e 'x'>]><ISO11783_TaskData />")]
    [InlineData("<SomethingElse />")]
    public void Unusable_input_throws_IsoXmlFormatException(string xml)
    {
        Assert.Throws<IsoXmlFormatException>(() => TaskDataXml.Read(xml));
    }

    [Fact]
    public void Malformed_xml_message_gives_its_position()
    {
        // .NET's own message is left out: trimmed apps may replace it with a resource key.
        var ex = Assert.Throws<IsoXmlFormatException>(() => TaskDataXml.Read("<ISO11783_TaskData><CTR></ISO11783_TaskData>"));

        Assert.Matches(@"^The file is not well-formed XML at line 1, position \d+\.$", ex.Message);
        Assert.IsType<System.Xml.XmlException>(ex.InnerException);
    }

    [Fact]
    public void A_document_type_declaration_is_named_in_the_message()
    {
        // A refused DTD has no position, so the message names both possibilities.
        var ex = Assert.Throws<IsoXmlFormatException>(() => TaskDataXml.Read("<!DOCTYPE x><ISO11783_TaskData />"));

        Assert.Equal(
            "The file is not well-formed XML, or contains a document type declaration (DTD), which is not read for security reasons.",
            ex.Message);
        Assert.Null(ex.Location?.Line);
    }

    /// <summary>Normalizes whitespace and attribute order so that documents can be compared.</summary>
    private static string Canonical(string xml)
    {
        var doc = XDocument.Parse(xml);
        foreach (var element in doc.Descendants().ToList())
        {
            var attributes = element.Attributes().OrderBy(a => a.Name.ToString(), System.StringComparer.Ordinal).ToList();
            element.ReplaceAttributes(attributes);
        }

        return doc.Root!.ToString(System.Xml.Linq.SaveOptions.None);
    }
}
