using System;
using System.Linq;
using System.Xml.Linq;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests;

public class UnknownContentTests
{
    private const string Xml =
        """
        <ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="x.xsd">
          <CTR A="CTR1" B="Miller" P094_Rating="5">
            <P094_Note Text="first" />
          </CTR>
        </ISO11783_TaskData>
        """;

    [Fact]
    public void Unknown_attributes_are_readable_without_namespace_declarations()
    {
        var root = TaskDataXml.Read(Xml).Root;

        Assert.Equal("5", root.Customers[0].GetUnknownAttributes()["P094_Rating"]);
        var rootAttributes = root.GetUnknownAttributes();
        Assert.Equal("x.xsd", rootAttributes[XNamespace.Get("http://www.w3.org/2001/XMLSchema-instance") + "noNamespaceSchemaLocation"]);
        Assert.Single(rootAttributes);
    }

    [Fact]
    public void Unknown_attributes_can_be_set_changed_and_removed()
    {
        var root = TaskDataXml.Read(Xml).Root;
        var customer = root.Customers[0];

        customer.SetUnknownAttribute("P094_Rating", "4");
        customer.SetUnknownAttribute("P094_Added", "yes");
        Assert.True(customer.RemoveUnknownAttribute("P094_Added"));
        Assert.False(customer.RemoveUnknownAttribute("P094_Added"));
        customer.SetUnknownAttribute(XNamespace.Get("urn:vendor") + "Flag", "1");

        var element = XDocument.Parse(TaskDataXml.WriteToString(root, null, out _)).Root!.Element("CTR")!;
        Assert.Equal("4", (string?)element.Attribute("P094_Rating"));
        Assert.Null(element.Attribute("P094_Added"));
        Assert.Equal("1", (string?)element.Attribute(XNamespace.Get("urn:vendor") + "Flag"));
    }

    [Fact]
    public void Standard_attributes_cannot_be_set_as_unknown()
    {
        var customer = new IsoCustomer();

        Assert.Throws<ArgumentException>(() => customer.SetUnknownAttribute("B", "Miller"));
        Assert.Throws<ArgumentException>(() => customer.SetUnknownAttribute(XNamespace.Xmlns + "v", "urn:vendor"));
    }

    [Fact]
    public void Unknown_elements_are_returned_as_copies()
    {
        var root = TaskDataXml.Read(Xml).Root;
        var customer = root.Customers[0];

        var copy = Assert.Single(customer.GetUnknownElements());
        copy.SetAttributeValue("Text", "changed");

        Assert.Equal("first", (string?)customer.GetUnknownElements()[0].Attribute("Text"));
    }

    [Fact]
    public void Added_unknown_elements_are_written_after_all_children()
    {
        var root = TaskDataXml.Read(Xml).Root;
        root.AddUnknownElement(new XElement("P094_Summary"));
        root.Tasks.Add(new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Planned });

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out _));

        Assert.Equal(["CTR", "TSK", "P094_Summary"], output.Root!.Elements().Select(e => e.Name.LocalName));
    }

    [Fact]
    public void Standard_elements_cannot_be_added_as_unknown()
    {
        var root = new IsoTaskData();

        Assert.Throws<ArgumentException>(() => root.AddUnknownElement(new XElement("TSK")));
    }

    [Fact]
    public void Unknown_elements_can_be_removed()
    {
        var root = TaskDataXml.Read(Xml).Root;
        var customer = root.Customers[0];
        customer.AddUnknownElement(new XElement("P094_Note", new XAttribute("Text", "second")));

        var removed = customer.RemoveUnknownElements(e => e.Name.LocalName == "P094_Note");

        Assert.Equal(2, removed);
        Assert.Empty(customer.GetUnknownElements());
    }

    [Fact]
    public void DeepClone_copies_unknown_content()
    {
        var root = TaskDataXml.Read(Xml).Root;
        root.Customers[0].AddUnknownElement(new XElement("P094_Extra"));

        var clone = root.DeepClone();

        Assert.Equal(["P094_Note", "P094_Extra"], clone.Customers[0].GetUnknownElements().Select(e => e.Name.LocalName));
        Assert.Equal("5", clone.Customers[0].GetUnknownAttributes()["P094_Rating"]);
    }
}
