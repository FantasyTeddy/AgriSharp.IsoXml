using System;
using System.Linq;
using System.Reflection;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Tests;

/// <summary>The help links of the descriptors: the catalog entry of each built-in code, at the library's version.</summary>
public class DiagnosticHelpLinkTests
{
    [Fact]
    public void Every_built_in_descriptor_links_to_its_entry_in_the_catalog()
    {
        var page = IsoXmlDiagnostics.DocsUrlFor(
            typeof(IsoXmlDiagnostics).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
        var descriptors = typeof(IsoXmlDiagnostics).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(DiagnosticDescriptor))
            .Select(p => (DiagnosticDescriptor)p.GetValue(null)!)
            .ToList();

        Assert.NotEmpty(descriptors);
        foreach (var descriptor in descriptors)
        {
            // GitHub makes the catalog's heading "### ISOX1001" the anchor "#isox1001", as the catalog's own table links
            // it. Compared as text: Uri.Equals ignores the fragment.
            Assert.Equal(page + "#" + descriptor.Id.ToLowerInvariant(), descriptor.HelpLink!.AbsoluteUri);
        }
    }

    [Theory]
    [InlineData("0.3.0+1af2ac1", "v0.3.0")]
    [InlineData("0.3.0", "v0.3.0")]
    [InlineData("0.3.0-alpha.0.2+1af2ac1", "main")]
    [InlineData("0.4.0-rc.1+1af2ac1", "main")]
    [InlineData("", "main")]
    [InlineData(null, "main")]
    public void The_help_links_point_at_the_release_or_main(string? informationalVersion, string reference) =>
        Assert.Equal(
            "https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/" + reference + "/docs/diagnostics.md",
            IsoXmlDiagnostics.DocsUrlFor(informationalVersion));

    [Fact]
    public void A_descriptor_of_an_app_has_a_help_link_only_if_given_one()
    {
        Assert.Null(new DiagnosticDescriptor("APP0001", "T", "M", DiagnosticSeverity.Info, DiagnosticCategory.Semantic).HelpLink);
        var link = new Uri("https://example.com/app0001");
        Assert.Same(link, new DiagnosticDescriptor("APP0001", "T", "M", DiagnosticSeverity.Info, DiagnosticCategory.Semantic, link).HelpLink);
    }
}
