using System;
using System.Xml.Linq;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Text that XML 1.0 cannot hold is refused when it is set, not when the set is saved.</summary>
public class XmlTextTests
{
    public static TheoryData<string> Invalid => new() { "A\u0001B", "\u0000", "A￾B", "A\uD800B", "\uDC00" };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void A_text_property_refuses_characters_that_XML_cannot_hold(string text)
    {
        var customer = new IsoCustomer { LastName = "Miller" };

        _ = Assert.Throws<ArgumentException>(() => customer.LastName = text);
        _ = Assert.Throws<ArgumentException>(() => customer.FirstName = text);
        Assert.Equal("Miller", customer.LastName);
        Assert.Null(customer.FirstName);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Unknown_content_refuses_characters_that_XML_cannot_hold(string text)
    {
        var customer = new IsoCustomer { LastName = "Miller" };

        _ = Assert.Throws<ArgumentException>(() => customer.SetUnknownAttribute("P094_Note", text));
        _ = Assert.Throws<ArgumentException>(() => customer.AddUnknownElement(new XElement("P094_Note", text)));
        _ = Assert.Throws<ArgumentException>(() => customer.AddUnknownElement(new XElement("P094_Note", new XElement("Inner", new XAttribute("A", text)))));
        _ = Assert.Throws<ArgumentException>(() => customer.AddUnknownElement(new XElement("P094_Note", new XComment(text))));
        _ = Assert.Throws<ArgumentException>(() => customer.SetUnknownAttribute(XName.Get("P094_Note", "urn:" + text), "1"));
        _ = Assert.Throws<ArgumentException>(() => customer.AddUnknownElement(new XElement(XName.Get("P094_Note", "urn:" + text))));
        _ = Assert.Throws<ArgumentException>(() => customer.AddUnknownElement(new XElement("P094_Note", new XAttribute(XName.Get("A", "urn:" + text), "1"))));
        Assert.Empty(customer.GetUnknownAttributes());
        Assert.Empty(customer.GetUnknownElements());
    }

    [Fact]
    public void Text_with_tabs_line_breaks_and_characters_beyond_the_basic_plane_is_accepted()
    {
        const string text = "Line 1\r\n\tLine 2 \U0001F69C";
        var customer = new IsoCustomer { LastName = text };
        customer.SetUnknownAttribute("P094_Note", text);
        customer.AddUnknownElement(new XElement("P094_Note", text));

        Assert.Equal(text, customer.LastName);
        Assert.Equal(text, customer.GetUnknownAttributes()["P094_Note"]);
        Assert.Equal(text, Assert.Single(customer.GetUnknownElements()).Value);
    }
}
