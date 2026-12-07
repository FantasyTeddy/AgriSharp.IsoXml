using System;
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

/// <summary>
/// The master data that tasks, fields and products refer to: workers (WKR, WAN), coded comments (CCG, CCT, CCL, CAN),
/// crop types and varieties (CTP, CVT), product groups (PGP), colour legends (CLD, CRG), cultural practices and
/// operation techniques (CPC, OTQ, OTR, OTP) and base stations (BSN).
/// </summary>
public sealed class MasterDataTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Body =
        """
        <BSN A="BSN1" B="Hilltop" C="52.123456789" D="7.5" E="61000"/>
        <CCG A="CCG1" B="Weeds"/>
        <CCT A="CCT1" B="Weed pressure" C="3" D="CCG1">
          <CCL A="CCL1" B="Low"/>
          <CCL A="CCL2" B="High"/>
        </CCT>
        <CLD A="CLD1" B="3">
          <CRG A="-2147483647" B="0" C="12"/>
          <CRG A="1" B="2147483647" C="254"/>
        </CLD>
        <CPC A="CPC1" B="Tillage"><OTR A="OTQ1"/></CPC>
        <CTP A="CTP1" B="Wheat" C="PGP2"><CVT A="CVT1" B="Winter wheat" C="PDT1"/></CTP>
        <OTQ A="OTQ1" B="Ploughing"/>
        <PDT A="PDT1" B="Seed" C="PGP1"/>
        <PFD A="PFD1" C="North field" D="52000" G="CTP1" H="CVT1"/>
        <PGP A="PGP1" B="Seeds" C="1"/>
        <PGP A="PGP2" B="Cereals" C="2"/>
        <TSK A="TSK1" F="WKR1" G="1">
          <OTP A="CPC1" B="OTQ1"/>
          <WAN A="WKR1"><ASP A="2026-05-04T08:00:00Z" D="1"/></WAN>
          <CAN A="CCT1" B="CCL2" C="Near the gate"><ASP A="2026-05-04T08:10:00Z" D="4"/></CAN>
        </TSK>
        <VPN A="VPN1" B="0" C="1" D="0" F="CLD1"/>
        <WKR A="WKR1" B="Miller" C="Anna" D="Main street 1" E="PO 12" F="12345" G="Hilltown" H="NRW" I="DE" J="+49 1" K="+49 2" L="L-77" M="anna@example.org"/>
        """;

    private static readonly string TaskData = Root + Body + "</ISO11783_TaskData>";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Master_data_is_read_with_typed_values_and_resolved_references()
    {
        var result = TaskDataXml.Read(TaskData);

        Assert.Empty(result.Diagnostics);
        var root = result.Root;
        var station = Assert.Single(root.BaseStations);
        Assert.Equal(("Hilltop", 52.123456789, 7.5, 61000L), (station.Designator, station.Latitude, station.Longitude, station.Altitude));

        var comment = Assert.Single(root.CodedComments);
        Assert.Equal(("Weed pressure", IsoCodedCommentScope.Continuous), (comment.Designator, comment.Scope));
        Assert.Same(root.CodedCommentGroups[0], comment.Group!.Target);
        Assert.Equal(["Low", "High"], comment.ListValues.Select(v => v.Designator));

        var legend = Assert.Single(root.ColourLegends);
        Assert.Equal((byte)3, legend.DefaultColour);
        Assert.Equal((-2147483647, 0, (byte)12), (legend.Ranges[0].Minimum, legend.Ranges[0].Maximum, legend.Ranges[0].Colour));
        Assert.Same(legend, root.ValuePresentations[0].ColourLegend!.Target);

        var practice = Assert.Single(root.CulturalPractices);
        Assert.Same(root.OperationTechniques[0], Assert.Single(practice.OperationTechniqueReferences).OperationTechnique!.Target);

        var crop = Assert.Single(root.CropTypes);
        Assert.Same(root.ProductGroups[1], crop.ProductGroup!.Target);
        Assert.Same(root.Products[0], crop.Varieties[0].Product!.Target);
        Assert.Same(root.ProductGroups[0], root.Products[0].ProductGroup!.Target);
        Assert.Equal([IsoProductGroupType.ProductGroup, IsoProductGroupType.CropType], root.ProductGroups.Select(g => g.Type!.Value));
        Assert.Same(crop, root.Partfields[0].CropType!.Target);
        Assert.Same(crop.Varieties[0], root.Partfields[0].CropVariety!.Target);

        var worker = Assert.Single(root.Workers);
        Assert.Equal(
            ("Miller", "Anna", "Main street 1", "PO 12", "12345", "Hilltown", "NRW", "DE", "+49 1", "+49 2", "L-77", "anna@example.org"),
            (worker.LastName, worker.FirstName, worker.Street, worker.POBox, worker.PostalCode, worker.City, worker.State, worker.Country, worker.Phone, worker.Mobile, worker.LicenseNumber, worker.EMail));

        var task = root.Tasks[0];
        Assert.Same(worker, task.ResponsibleWorker!.Target);
        var practiceOfTask = Assert.Single(task.OperationTechniquePractices);
        Assert.Same(practice, practiceOfTask.CulturalPractice!.Target);
        Assert.Same(root.OperationTechniques[0], practiceOfTask.OperationTechnique!.Target);
        var allocation = Assert.Single(task.WorkerAllocations);
        Assert.Same(worker, allocation.Worker!.Target);
        Assert.Equal(IsoAllocationStampType.Planned, Assert.Single(allocation.AllocationStamps).Type);
        var note = Assert.Single(task.CommentAllocations);
        Assert.Same(comment, note.CodedComment!.Target);
        Assert.Same(comment.ListValues[1], note.ListValue!.Target);
        Assert.Equal("Near the gate", note.FreeText);
        Assert.Equal(IsoAllocationStampType.Effective, Assert.Single(note.AllocationStamps).Type);
    }

    [Fact]
    public void Master_data_round_trips_unchanged()
    {
        var root = TaskDataXml.Read(TaskData).Root;

        var output = TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(Canonical(TaskData), Canonical(output));
    }

    [Fact]
    public void Writing_version_3_reports_version_4_master_data()
    {
        var root = TaskDataXml.Read(TaskData).Root;
        root.VersionMajor = IsoVersion.V3;
        var station = root.BaseStations[0];
        root.BaseStations.Clear();
        root.CropTypes[0].ProductGroup = null;
        root.CropTypes[0].Varieties[0].Product = null;
        foreach (var group in root.ProductGroups)
        {
            group.Type = null;
        }

        TaskDataXml.WriteToString(root, null, out var valid);
        root.BaseStations.Add(station);
        root.CropTypes[0].ProductGroup = new Ref<IsoProductGroup>(root.ProductGroups[1]);
        root.CropTypes[0].Varieties[0].Product = new Ref<IsoProduct>(root.Products[0]);
        root.ProductGroups[0].Type = IsoProductGroupType.CropType;
        TaskDataXml.WriteToString(root, null, out var newer);

        Assert.Empty(valid);
        Assert.Equal(4, newer.Count(d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion));
    }

    [Fact]
    public void Missing_required_attributes_are_reported()
    {
        var xml = Root + """
            <BSN/><CCG/><CCT><CCL/></CCT><CLD><CRG/></CLD><CPC><OTR/></CPC><CTP><CVT/></CTP><OTQ/><PGP/><WKR/>
            <TSK A="TSK1" G="1"><OTP/><WAN/><CAN/></TSK>
            </ISO11783_TaskData>
            """;

        var result = TaskDataXml.Read(xml);

        // BSN 5, CCG 2, CCT 3, CCL 2, CLD 1, CRG 3, CPC 2, OTR 1, CTP 2, CVT 2, OTQ 2, PGP 2, WKR 2, OTP 1, WAN 1.
        Assert.Equal(31, result.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute));
    }

    [Theory]
    [InlineData("BSN", """<BSN A="BSN1" B="Hilltop" C="52" D="7" E="0"/>""")]
    [InlineData("CCG", """<CCG A="CCG1" B="Weeds"/>""")]
    [InlineData("CCT", """<CCT A="CCT1" B="Weeds" C="1"/>""")]
    [InlineData("CLD", """<CLD A="CLD1"><CRG A="0" B="1" C="2"/></CLD>""")]
    [InlineData("CPC", """<CPC A="CPC1" B="Tillage"/>""")]
    [InlineData("CTP", """<CTP A="CTP1" B="Wheat"/>""")]
    [InlineData("OTQ", """<OTQ A="OTQ1" B="Ploughing"/>""")]
    [InlineData("PGP", """<PGP A="PGP1" B="Seeds"/>""")]
    [InlineData("WKR", """<WKR A="WKR1" B="Miller"/>""")]
    public async Task Master_data_in_an_external_file_is_typed_and_written_back_to_it(string code, string element)
    {
        var file = code + "00001";
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + $"""<XFR A="{file}" B="1"/></ISO11783_TaskData>"""));
        store.SetFile(file + ".XML", Encoding.UTF8.GetBytes("<XFC>" + element + "</XFC>"));

        var result = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var target = new MemoryTaskDataStore();
        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        var typed = Assert.Single(result.TaskDataSet.TaskData.GetChildElements(), e => e is not IsoExternalFileReference);
        Assert.Equal(code, typed.ElementCode);
        Assert.Equal(file, result.TaskDataSet.GetExternalFile(typed));
        Assert.Equal(Canonical("<XFC>" + element + "</XFC>"), Canonical(Encoding.UTF8.GetString(target.GetFile(file + ".XML"))));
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
