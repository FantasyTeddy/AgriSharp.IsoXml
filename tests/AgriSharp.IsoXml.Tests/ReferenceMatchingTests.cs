using System.Linq;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests;

/// <summary>References match the exact ID text first, then numerically with a warning.</summary>
public class ReferenceMatchingTests
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    [Fact]
    public void Exact_spelling_with_leading_zeros_resolves_silently()
    {
        var result = TaskDataXml.Read(Header + """<CTR A="CTR01" B="A" /><TSK A="TSK1" C="CTR01" G="1" /></ISO11783_TaskData>""");

        Assert.Same(result.Root.Customers[0], result.Root.Tasks[0].Customer!.Target);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Numeric_match_resolves_with_a_warning_and_keeps_the_spelling()
    {
        var result = TaskDataXml.Read(Header + """<CTR A="CTR1" B="A" /><TSK A="TSK1" C="CTR01" G="1" /></ISO11783_TaskData>""");

        Assert.Same(result.Root.Customers[0], result.Root.Tasks[0].Customer!.Target);
        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.ReferenceMatchedNumerically, warning.Descriptor);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);

        var output = XDocument.Parse(TaskDataXml.WriteToString(result.Root, null, out _));
        Assert.Equal("CTR01", (string?)output.Root!.Element("TSK")!.Attribute("C"));
    }

    [Fact]
    public void Normalize_writes_the_target_spelling()
    {
        var root = TaskDataXml.Read(Header + """<CTR A="CTR1" B="A" /><TSK A="TSK1" C="CTR01" G="1" /></ISO11783_TaskData>""").Root;

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, new XmlWriteOptions(XmlWriteMode.Normalize), out _));

        Assert.Equal("CTR1", (string?)output.Root!.Element("TSK")!.Attribute("C"));
    }

    [Fact]
    public void Ids_differing_only_in_spelling_stay_reachable_by_exact_text()
    {
        var result = TaskDataXml.Read(
            Header + """
            <CTR A="CTR1" B="First" />
            <CTR A="CTR01" B="Second" />
            <TSK A="TSK1" C="CTR01" G="1" />
            <TSK A="TSK2" C="CTR1" G="1" />
            <TSK A="TSK3" C="CTR001" G="1" />
            </ISO11783_TaskData>
            """);

        var tasks = result.Root.Tasks;
        Assert.Equal("Second", tasks[0].Customer!.Target!.LastName);
        Assert.Equal("First", tasks[1].Customer!.Target!.LastName);
        Assert.Equal("First", tasks[2].Customer!.Target!.LastName);   // numeric fallback: the first one wins
        Assert.Equal(
            ["ISOX2005", "ISOX2006"],
            result.Diagnostics.Select(d => d.Code).OrderBy(c => c, System.StringComparer.Ordinal));
    }

    [Fact]
    public void Exact_duplicates_are_errors()
    {
        var result = TaskDataXml.Read(Header + """<CTR A="CTR01" B="A" /><CTR A="CTR01" B="B" /></ISO11783_TaskData>""");

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.DuplicateId, error.Descriptor);
        Assert.Contains("CTR01", error.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Changing_the_target_id_updates_a_numerically_matched_reference()
    {
        var root = TaskDataXml.Read(Header + """<CTR A="CTR1" B="A" /><TSK A="TSK1" C="CTR01" G="1" /></ISO11783_TaskData>""").Root;
        root.Customers[0].Id = new IsoId("CTR", 7);

        var output = XDocument.Parse(TaskDataXml.WriteToString(root, null, out _));

        Assert.Equal("CTR7", (string?)output.Root!.Element("TSK")!.Attribute("C"));
    }
}
