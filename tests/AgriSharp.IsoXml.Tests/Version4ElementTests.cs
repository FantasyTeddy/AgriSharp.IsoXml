using System;
using System.Linq;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// The elements version 4 added: guidance groups, patterns, allocations and shifts (GGP, GPN, GAN, GST), task
/// controller capabilities (TCC), control assignments (CAT) and product relations (PRN).
/// </summary>
public sealed class Version4ElementTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="2">""";

    private const string Body =
        """
        <BSN A="BSN1" B="Hilltop" C="52.1" D="7.5" E="61000"/>
        <PDT A="PDT1" B="Mixture" F="2"><PRN A="PDT2" B="750"/><PRN A="PDT3" B="250"/></PDT>
        <PDT A="PDT2" B="Water"/>
        <PDT A="PDT3" B="Herbicide"/>
        <PFD A="PFD1" C="North field" D="52000">
          <GGP A="GGP1" B="Tramlines">
            <GPN A="GPN1" B="AB 1" C="1" D="2" E="1" F="4" G="87.5" H="25000" I="4" J="0.02" K="0.05" L="BSN1" M="EPSG:4326" N="10" O="12">
              <LSG A="5"><PNT A="6" C="52.1" D="7.5"/><PNT A="7" C="52.2" D="7.5"/></LSG>
            </GPN>
            <PLN A="1"><LSG A="1"><PNT A="2" C="52.1" D="7.5"/><PNT A="2" C="52.2" D="7.5"/><PNT A="2" C="52.2" D="7.6"/></LSG></PLN>
          </GGP>
        </PFD>
        <TCC A="A00084000E2A9B12" B="Terminal" C="4" D="31" E="1" F="36" G="16"/>
        <TSK A="TSK1" E="PFD1" G="1">
          <CAT A="A00084000E2A9B12" B="A00084000E2A9B13" C="00000000406E65" D="00000000406E66" E="1" F="4095" G="0001"><ASP A="2026-05-04T08:00:00Z" D="4"/></CAT>
          <GAN A="GGP1"><ASP A="2026-05-04T08:00:00Z" D="1"/><GST A="GGP1" B="GPN1" C="-150" D="200" E="-2147483648"><ASP A="2026-05-04T08:05:00Z" D="4"/></GST></GAN>
        </TSK>
        """;

    private static readonly string TaskData = Root + Body + "</ISO11783_TaskData>";

    [Fact]
    public void Version_4_elements_are_read_with_typed_values_and_resolved_references()
    {
        var result = TaskDataXml.Read(TaskData);

        Assert.Empty(result.Diagnostics);
        var root = result.Root;
        var mixture = root.Products[0];
        Assert.Equal([(root.Products[1], 750), (root.Products[2], 250)], mixture.ProductRelations.Select(r => (r.Product!.Target!, r.QuantityValue)));

        var group = Assert.Single(root.Partfields[0].GuidanceGroups);
        Assert.Equal("Tramlines", group.Designator);
        Assert.Single(group.Polygons);
        var pattern = Assert.Single(group.Patterns);
        Assert.Equal(
            (IsoGuidancePatternType.AB, IsoGuidancePatternOption.CounterClockwise, IsoGuidancePatternPropagationDirection.Both, IsoGuidancePatternExtension.NoExtensions),
            (pattern.Type, pattern.Option, pattern.PropagationDirection, pattern.Extension));
        Assert.Equal((87.5, 25000u, IsoGnssMethod.RtkFixedInteger, 0.02, 0.05), (pattern.Heading, pattern.Radius, pattern.GnssMethod, pattern.HorizontalAccuracy, pattern.VerticalAccuracy));
        Assert.Same(root.BaseStations[0], pattern.BaseStation!.Target);
        Assert.Equal(("EPSG:4326", 10u, 12u), (pattern.OriginalSrid, pattern.NumberOfSwathsLeft, pattern.NumberOfSwathsRight));
        Assert.Equal([IsoPointType.GuidanceReferenceA, IsoPointType.GuidanceReferenceB], Assert.Single(pattern.LineStrings).Points.Select(p => p.Type!.Value));

        var capabilities = Assert.Single(root.TaskControllerCapabilities);
        Assert.Equal(new IsoName(0xA00084000E2A9B12), capabilities.ControlFunctionName);
        Assert.Equal(("Terminal", IsoTaskControllerVersion.E2Fdis, (byte)31, (byte)1, (byte)36, (byte)16), (capabilities.Designator, capabilities.VersionNumber, capabilities.ProvidedCapabilities, capabilities.NumberOfBoomsSectionControl, capabilities.NumberOfSectionsSectionControl, capabilities.NumberOfControlChannels));

        var task = root.Tasks[0];
        var assignment = Assert.Single(task.ControlAssignments);
        Assert.Equal((new IsoName(0xA00084000E2A9B12), new IsoName(0xA00084000E2A9B13)), (assignment.SourceClientName, assignment.UserClientName));
        Assert.Equal(("00000000406E65", "00000000406E66"), (assignment.SourceDeviceStructureLabel.ToString(), assignment.UserDeviceStructureLabel.ToString()));
        Assert.Equal(((ushort)1, (ushort)4095, new IsoDdi(1)), (assignment.SourceDeviceElementNumber, assignment.UserDeviceElementNumber, assignment.Ddi));
        Assert.Single(assignment.AllocationStamps);

        var allocation = Assert.Single(task.GuidanceAllocations);
        Assert.Same(group, allocation.GuidanceGroup!.Target);
        Assert.Equal(IsoAllocationStampType.Planned, Assert.Single(allocation.AllocationStamps).Type);
        var shift = Assert.Single(allocation.Shifts);
        Assert.Same(group, shift.GuidanceGroup!.Target);
        Assert.Same(pattern, shift.GuidancePattern!.Target);
        Assert.Equal((-150, 200, int.MinValue), (shift.EastShift, shift.NorthShift, shift.PropagationOffset));
        Assert.Single(shift.AllocationStamps);
    }

    [Fact]
    public void Version_4_elements_round_trip_unchanged()
    {
        var root = TaskDataXml.Read(TaskData).Root;

        var output = TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(Canonical(TaskData), Canonical(output));
    }

    [Fact]
    public void Writing_version_3_reports_each_version_4_element()
    {
        var root = TaskDataXml.Read(TaskData).Root;
        root.VersionMajor = IsoVersion.V3;
        root.BaseStations.Clear();
        root.Products[0].Type = null;

        TaskDataXml.WriteToString(root, null, out var diagnostics);

        // PRN ×2, GGP, GPN, the guidance point types A and B, TCC, CAT, GAN, GST.
        Assert.Equal(10, diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion));
    }

    [Fact]
    public void Missing_required_attributes_are_reported()
    {
        var xml = Root + """
            <PDT A="PDT1" B="Mixture"><PRN/></PDT>
            <PFD A="PFD1" C="North field" D="52000"><GGP><GPN/></GGP></PFD>
            <TCC/>
            <TSK A="TSK1" G="1"><CAT/><GAN><GST/></GAN></TSK>
            </ISO11783_TaskData>
            """;

        var result = TaskDataXml.Read(xml);

        // PRN 2, GGP 1, GPN 2, TCC 7, CAT 7, GAN 1; GST has none.
        Assert.Equal(20, result.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute));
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
