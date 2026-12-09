using System.Collections.Generic;
using System.Linq;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Finding an element of the task data by its ID.</summary>
public sealed class FindTests
{
    private const string Header =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Device =
        """<DVC A="DVC1" B="Sprayer" C="2.1" D="A00084000E2A9B12" E="SN-7" F="31303030303030" G="FF656E00000000">"""
        + """<DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"/><DET A="DET2" B="2" C="4" D="Section 1" E="1" F="1"/></DVC>""";

    private static IsoTaskData Read(string children) => TaskDataXml.Read(Header + children + "</ISO11783_TaskData>").Root;

    [Fact]
    public void Finds_a_top_level_element()
    {
        var data = Read("""<CTR A="CTR1" B="Miller"/><CTR A="CTR2" B="Smith"/>""");

        Assert.Same(data.Customers[1], data.Find(IsoId.Parse("CTR2")));
    }

    [Fact]
    public void Finds_a_nested_element()
    {
        var data = Read(Device);

        Assert.Same(data.Devices[0].Elements[1], data.Find(IsoId.Parse("DET2")));
    }

    [Fact]
    public void Finds_points_polygons_and_line_strings_by_their_ids()
    {
        var data = Read("""<PFD A="PFD1" C="Field" D="1000"><PLN A="1" E="PLN5"><LSG A="1" F="LSG3"><PNT A="2" C="47.5" D="8.5" G="PNT9"/></LSG></PLN></PFD>""");
        var polygon = data.Partfields[0].Polygons[0];

        Assert.Same(polygon, data.Find(IsoId.Parse("PLN5")));
        Assert.Same(polygon.LineStrings[0], data.Find(IsoId.Parse("LSG3")));
        Assert.Same(polygon.LineStrings[0].Points[0], data.Find(IsoId.Parse("PNT9")));
    }

    [Fact]
    public void Points_polygons_and_line_strings_are_identifiable()
    {
        var data = Read("""<PFD A="PFD1" C="Field" D="1000"><PLN A="1" E="PLN5"><LSG A="1" F="LSG3"><PNT A="2" C="47.5" D="8.5" G="PNT9"/></LSG></PLN></PFD>""");
        var polygon = data.Partfields[0].Polygons[0];
        IIsoIdentifiable[] elements = [polygon, polygon.LineStrings[0], polygon.LineStrings[0].Points[0]];

        Assert.Equal(["PLN5", "LSG3", "PNT9"], elements.Select(e => e.Id.ToString()));
    }

    [Fact]
    public void A_dictionary_of_the_partfields_finds_what_Find_finds()
    {
        var data = Read("""<PFD A="PFD1" C="A" D="1"/><PFD A="PFD01" C="B" D="1"/><PFD A="PFD2" C="C" D="1"/><PFD C="D" D="1"/>""");

        // As getting-started.md shows it.
        var partfields = new Dictionary<IsoId, IsoPartfield>();
        foreach (var partfield in data.Partfields)
        {
            if (partfield.Id is { } id && !partfields.ContainsKey(id))
            {
                partfields.Add(id, partfield);   // keep the first of several with one ID, as Find does
            }
        }

        Assert.Equal(2, partfields.Count);
        Assert.All(partfields, p => Assert.Same(data.Find(p.Key), p.Value));
        Assert.Same(data.Partfields[0], partfields[IsoId.Parse("PFD1")]);
    }

    [Fact]
    public void An_unknown_id_finds_nothing()
    {
        var data = Read("""<CTR A="CTR1" B="Miller"/>""");

        Assert.Null(data.Find(IsoId.Parse("CTR2")));
        Assert.Null(data.Find(IsoId.Parse("FRM1")));
    }

    [Fact]
    public void Ids_compare_by_type_code_and_number()
    {
        var data = Read("""<CTR A="CTR01" B="Miller"/>""");

        Assert.Same(data.Customers[0], data.Find(IsoId.Parse("CTR1")));
    }

    [Fact]
    public void The_first_of_several_elements_with_the_id_is_found()
    {
        var data = Read("""<CTR A="CTR1" B="Miller"/><CTR A="CTR1" B="Smith"/>""");

        Assert.Same(data.Customers[0], data.Find(IsoId.Parse("CTR1")));
    }

    [Fact]
    public void The_typed_find_returns_only_an_element_of_that_type()
    {
        var data = Read("""<CTR A="CTR1" B="Miller"/>""");

        Assert.Same(data.Customers[0], data.Find<IsoCustomer>(IsoId.Parse("CTR1")));
        Assert.Null(data.Find<IsoFarm>(IsoId.Parse("CTR1")));
    }

    [Fact]
    public void An_element_added_in_code_is_found()
    {
        var data = Read(string.Empty);
        var customer = new IsoCustomer { Id = IsoId.Parse("CTR7"), LastName = "New" };
        data.Customers.Add(customer);

        Assert.Same(customer, data.Find(IsoId.Parse("CTR7")));
    }
}
