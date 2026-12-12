using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Treatment zones (TZN), process data variables (PDV), products (PDT) and value presentations (VPN).</summary>
public sealed class PrescriptionTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Content =
        """
        <DVC A="DVC1" B="Spreader" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
          <DET A="DET1" B="1" C="1" D="Spreader" E="0" F="0"/>
        </DVC>
        <PDT A="PDT1" B="Urea" D="VPN1" E="0001" F="1" G="100" H="800" I="0" J="0"/>
        <TSK A="TSK1" G="1">
          <TZN A="1" B="Low" C="2">
            <PDV A="0001" B="10000" C="PDT1" D="DET1" E="VPN1" F="5" G="1"><PDV A="0006" B="3"/></PDV>
          </TZN>
          <TZN A="2"><PDV A="0001" B="-20000" C="PDT1"/></TZN>
        </TSK>
        <VPN A="VPN1" B="0" C="0.01" D="1" E="kg/ha"/>
        """;

    private static readonly string TaskData = Root + Content + "</ISO11783_TaskData>";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Zones_variables_products_and_presentations_are_read_with_references_resolved()
    {
        var result = TaskDataXml.Read(TaskData);

        Assert.Empty(result.Diagnostics);
        var root = result.Root;
        var product = Assert.Single(root.Products);
        var presentation = Assert.Single(root.ValuePresentations);
        Assert.Equal("Urea", product.Designator);
        Assert.Same(presentation, product.ValuePresentation!.Target);
        Assert.Equal(new IsoDdi(1), product.QuantityDdi);
        Assert.Equal(IsoProductType.Single, product.Type);
        Assert.Equal(100, product.MixtureRecipeQuantity);
        Assert.Equal(800, product.DensityMassPerVolume);
        Assert.Equal(0, product.DensityMassPerCount);
        Assert.Equal(0, product.DensityVolumePerCount);

        var zones = root.Tasks[0].TreatmentZones;
        Assert.Equal([1, 2], zones.Select(z => (int)z.Code));
        Assert.Equal("Low", zones[0].Designator);
        Assert.Equal((byte)2, zones[0].Colour);
        Assert.Null(zones[1].Colour);

        var variable = Assert.Single(zones[0].ProcessDataVariables);
        Assert.Equal(new IsoDdi(1), variable.Ddi);
        Assert.Equal(10000, variable.Value);
        Assert.Same(product, variable.Product!.Target);
        Assert.Same(root.Devices[0].Elements[0], variable.DeviceElement!.Target);
        Assert.Same(presentation, variable.ValuePresentation!.Target);
        Assert.Equal(5, variable.ActualCulturalPracticeValue);
        Assert.Equal(1, variable.ElementTypeInstanceValue);
        var nested = Assert.Single(variable.ProcessDataVariables);
        Assert.Equal(new IsoDdi(6), nested.Ddi);
        Assert.Equal(3, nested.Value);
        Assert.Equal(-20000, zones[1].ProcessDataVariables[0].Value);

        Assert.Equal(0, presentation.Offset);
        Assert.Equal(0.01, presentation.Scale);
        Assert.Equal((byte)1, presentation.NumberOfDecimals);
        Assert.Equal("kg/ha", presentation.UnitDesignator);
    }

    [Fact]
    public void Zones_variables_products_and_presentations_round_trip_unchanged()
    {
        var root = TaskDataXml.Read(TaskData).Root;

        var output = TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(Canonical(TaskData), Canonical(output));
    }

    [Fact]
    public void Writing_version_3_reports_version_4_product_and_variable_attributes()
    {
        var root = TaskDataXml.Read(TaskData).Root;
        root.VersionMajor = IsoVersion.V3;

        TaskDataXml.WriteToString(root, null, out var withVersion4);
        var product = root.Products[0];
        product.Type = null;
        product.MixtureRecipeQuantity = null;
        product.DensityMassPerVolume = null;
        product.DensityMassPerCount = null;
        product.DensityVolumePerCount = null;
        var variable = root.Tasks[0].TreatmentZones[0].ProcessDataVariables[0];
        variable.ActualCulturalPracticeValue = null;
        variable.ElementTypeInstanceValue = null;
        TaskDataXml.WriteToString(root, null, out var valid);

        Assert.Equal(7, withVersion4.Count(d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion));
        Assert.Empty(valid);
    }

    [Fact]
    public void A_value_presentation_gives_the_offset_and_scaled_value()
    {
        var presentation = new IsoValuePresentation { Id = new IsoId("VPN", 1), Offset = -100, Scale = 0.5, NumberOfDecimals = 1 };

        Assert.Equal(450, presentation.GetDisplayValue(1000));
        Assert.Equal(-50, presentation.GetDisplayValue(0));
        Assert.Null(new IsoValuePresentation { Offset = 0 }.GetDisplayValue(1));
        Assert.Null(new IsoValuePresentation { Scale = 0.5 }.GetDisplayValue(1));
        Assert.Null(new IsoValuePresentation { Offset = 0, Scale = 0 }.GetDisplayValue(1));
    }

    [Fact]
    public void A_value_is_shown_as_grids_md_formats_it()
    {
        var presentation = new IsoValuePresentation { Offset = -100, Scale = 0.5, NumberOfDecimals = 2, UnitDesignator = "kg/ha" };

        Assert.Equal("450.00 kg/ha", Shown(presentation, 1000));
        // A half: "F0" alone gives 3 on .NET Framework and 2 on .NET, so this guards the Math.Round on .NET Framework only.
        Assert.Equal("2", Shown(new IsoValuePresentation { Offset = 0, Scale = 0.5, NumberOfDecimals = 0 }, 5));
        Assert.Equal("5", Shown(new IsoValuePresentation { Offset = 0, Scale = 0, UnitDesignator = "kg/ha" }, 5));
        Assert.Equal("5", Shown(null, 5));
        Assert.Equal("0.25 m", Shown(new IsoDeviceValuePresentation { Offset = 0, Scale = 0.001, NumberOfDecimals = 2, UnitDesignator = "m" }, 250));
    }

    [Fact]
    public void A_value_presentation_built_in_code_as_grids_md_shows_it_needs_its_offset()
    {
        // As grids.md shows it.
        var presentation = new IsoValuePresentation
        {
            Id = new IsoId("VPN", 1), Offset = 0, Scale = 0.01, NumberOfDecimals = 2, UnitDesignator = "l/ha",
        };

        Assert.Equal(12.34, presentation.GetDisplayValue(1234)!.Value, 9);
        var withoutOffset = new IsoValuePresentation { Id = new IsoId("VPN", 2), Scale = 0.01, NumberOfDecimals = 2 };
        Assert.Null(withoutOffset.GetDisplayValue(1234));
        var root = new IsoTaskData { ManagementSoftwareManufacturer = "FMIS", ManagementSoftwareVersion = "1.0" };
        root.ValuePresentations.Add(withoutOffset);
        TaskDataXml.WriteToString(root, null, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute && d.Message.Contains("(VPN.B)", StringComparison.Ordinal));
    }

    // The example of grids.md, "Showing a value".
    private static string Shown(IIsoValuePresentation? presentation, long raw) =>
        presentation?.GetDisplayValue(raw) is double shown
            ? Math.Round(shown, presentation.NumberOfDecimals).ToString("F" + presentation.NumberOfDecimals, CultureInfo.InvariantCulture)
                + (string.IsNullOrWhiteSpace(presentation.UnitDesignator) ? "" : " " + presentation.UnitDesignator)
            : raw.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public async Task Products_and_value_presentations_can_be_in_external_files()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            Root
            + """<XFR A="PDT00001" B="1"/><TSK A="TSK1" G="1"><TZN A="1"><PDV A="0001" B="5" C="PDT1" E="VPN1"/></TZN></TSK>"""
            + "</ISO11783_TaskData>"));
        store.SetFile("PDT00001.XML", Encoding.UTF8.GetBytes(
            """<XFC><PDT A="PDT1" B="Urea" D="VPN1"/><VPN A="VPN1" B="0" C="1" D="0"/></XFC>"""));

        var result = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);

        var root = result.TaskDataSet.TaskData;
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        var variable = root.Tasks[0].TreatmentZones[0].ProcessDataVariables[0];
        Assert.Same(Assert.Single(root.Products), variable.Product!.Target);
        Assert.Same(Assert.Single(root.ValuePresentations), variable.ValuePresentation!.Target);
        Assert.Same(root.ValuePresentations[0], root.Products[0].ValuePresentation!.Target);
        Assert.Equal("PDT00001", result.TaskDataSet.GetExternalFile(root.Products[0]));
    }

    private static string Canonical(string xml)
    {
        var doc = XDocument.Parse(xml);
        foreach (var element in doc.Descendants().ToList())
        {
            element.ReplaceAttributes(element.Attributes().OrderBy(a => a.Name.ToString(), StringComparer.Ordinal).ToList());
        }

        return doc.Root!.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }
}
