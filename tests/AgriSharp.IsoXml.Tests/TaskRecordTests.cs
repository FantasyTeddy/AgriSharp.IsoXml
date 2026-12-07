using System;
using System.Linq;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// What a task records about its work: times with positions and logged values (TIM, PTN, DLV), device and product
/// allocations with allocation stamps (DAN, PAN, ASP), connections (CNN) and data log triggers (DLT).
/// </summary>
public sealed class TaskRecordTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="2">""";

    private const string Referenced =
        """
        <DVC A="DVC1" D="A00084000E2A9B12" F="31303030303030" G="FF656E00000000">
          <DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"/>
        </DVC>
        <PDT A="PDT1" B="Urea"/>
        <PDT A="PDT2" B="Urea, coated"/>
        """;

    private const string Task =
        """
        <TSK A="TSK1" G="4">
          <TIM A="2026-05-04T08:00:00+02:00" B="2026-05-04T09:30:00.5+02:00" C="5400" D="4">
            <PTN A="52.123456789" B="7.5" C="432100" D="4" E="1.2" F="0.8" G="12" H="21600000" I="16925"/>
            <PTN A="52.2" B="7.6" D="9"/>
            <DLV A="0074" B="125000" C="DET1"/>
            <DLV A="0075" B="-3" C="DET1" D="65280" E="0" F="31"/>
          </TIM>
          <DAN A="A00084000E2A9B12" B="FFFFFFFFFFFFFFFF" C="DVC1"><ASP A="2026-05-04T08:00:00Z" D="4"/></DAN>
          <CNN A="DVC1" B="DET1" C="DVC1" D="DET1"/>
          <PAN A="PDT1" B="0001" C="1000" D="3" E="DET1" F="VPN1" G="PDT2"><ASP A="2026-05-04T08:00:00" C="60" D="1"/></PAN>
          <DLT A="0074" B="31" C="1000" D="1000" E="-5" F="5" G="1" H="DET1" I="VPN1" J="65280" K="0" L="31"/>
        </TSK>
        """;

    private const string Presentation = """<VPN A="VPN1" B="0" C="0.001" D="2"/>""";

    private static readonly string TaskData = Root + Referenced + Task + Presentation + "</ISO11783_TaskData>";

    [Fact]
    public void A_task_record_is_read_with_typed_values()
    {
        var result = TaskDataXml.Read(TaskData);

        Assert.Empty(result.Diagnostics);
        var task = Assert.Single(result.Root.Tasks);
        var time = Assert.Single(task.Times);
        Assert.Equal(new IsoDateTime(new DateTime(2026, 5, 4, 8, 0, 0), TimeSpan.FromHours(2)), time.Start);
        Assert.Equal(new IsoDateTime(new DateTime(2026, 5, 4, 9, 30, 0, 500), TimeSpan.FromHours(2)), time.Stop);
        Assert.Equal(TimeSpan.FromSeconds(5400), time.Duration);
        Assert.Equal(IsoTimeType.Effective, time.Type);

        var start = time.Positions[0];
        Assert.Equal(52.123456789, start.Latitude);
        Assert.Equal(7.5, start.Longitude);
        Assert.Equal(432_100L, start.Altitude);
        Assert.Equal(IsoPositionStatus.RtkFixedInteger, start.PositionStatus);
        Assert.Equal(1.2, start.Pdop);
        Assert.Equal(0.8, start.Hdop);
        Assert.Equal((byte)12, start.Satellites);
        Assert.Equal(TimeSpan.FromHours(6), start.GpsUtcTime);
        Assert.Equal(new DateTime(2026, 5, 4, 0, 0, 0, DateTimeKind.Utc), start.GpsUtcDate);
        Assert.Equal(DateTimeKind.Utc, start.GpsUtcDate!.Value.Kind);
        Assert.Equal((IsoPositionStatus)9, time.Positions[1].PositionStatus);
        Assert.Null(time.Positions[1].Altitude);

        var logged = time.DataLogValues[1];
        Assert.Equal(new IsoDdi(0x0075), logged.Ddi);
        Assert.Equal(-3, logged.Value);
        Assert.Equal("DET1", logged.DeviceElement!.Id.ToString());
        Assert.Same(result.Root.Devices[0].Elements[0], logged.DeviceElement.Target);
        Assert.Equal(65280u, logged.Pgn);
        Assert.Equal((byte)0, logged.PgnStartBit);
        Assert.Equal((byte)31, logged.PgnStopBit);

        var device = Assert.Single(task.DeviceAllocations);
        Assert.Equal(new IsoName(0xA00084000E2A9B12), device.ClientName);
        Assert.Equal(new IsoName(ulong.MaxValue), device.ClientNameMask);
        Assert.Same(result.Root.Devices[0], device.Device!.Target);
        Assert.Equal(IsoAllocationStampType.Effective, Assert.Single(device.AllocationStamps).Type);
        Assert.Equal(TimeSpan.Zero, device.AllocationStamps[0].Start.Offset);

        var connection = Assert.Single(task.Connections);
        Assert.Same(result.Root.Devices[0], connection.FirstDevice!.Target);
        Assert.Same(result.Root.Devices[0].Elements[0], connection.SecondDeviceElement!.Target);

        var product = Assert.Single(task.ProductAllocations);
        Assert.Same(result.Root.Products[0], product.Product!.Target);
        Assert.Equal(new IsoDdi(0x0001), product.QuantityDdi);
        Assert.Equal(1000, product.QuantityValue);
        Assert.Equal(IsoTransferMode.Remainder, product.TransferMode);
        Assert.Same(result.Root.Products[1], product.ProductSubType!.Target);
        var stamp = Assert.Single(product.AllocationStamps);
        Assert.Null(stamp.Start.Offset);
        Assert.Equal(TimeSpan.FromMinutes(1), stamp.Duration);
        Assert.Equal(IsoAllocationStampType.Planned, stamp.Type);

        var trigger = Assert.Single(task.DataLogTriggers);
        Assert.Equal(new IsoDdi(0x0074), trigger.Ddi);
        Assert.Equal((IsoTriggerMethods)31, trigger.TriggerMethods);
        Assert.Equal(1000, trigger.DistanceInterval);
        Assert.Equal(TimeSpan.FromSeconds(1), trigger.TimeInterval);
        Assert.Equal((-5, 5, 1), (trigger.ThresholdMinimum, trigger.ThresholdMaximum, trigger.ThresholdChange));
        Assert.Same(result.Root.ValuePresentations[0], trigger.ValuePresentation!.Target);
        Assert.Equal(65280u, trigger.Pgn);
    }

    [Fact]
    public void A_task_record_round_trips_unchanged()
    {
        var root = TaskDataXml.Read(TaskData).Root;

        var output = TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(Canonical(TaskData), Canonical(output));
    }

    [Fact]
    public void Values_written_differently_are_kept_as_written()
    {
        var xml = TaskData.With("C=\"5400\"", "C=\"+05400\"", "T08:00:00+02:00", "T08:00:00.000000000+02:00", "I=\"16925\"", "I=\"016925\"");
        var result = TaskDataXml.Read(xml);

        var output = TaskDataXml.WriteToString(result.Root, null, out _);
        var normalized = TaskDataXml.WriteToString(result.Root, new XmlWriteOptions(Normalize: true), out _);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(TimeSpan.FromSeconds(5400), result.Root.Tasks[0].Times[0].Duration);
        Assert.Equal(Canonical(xml), Canonical(output));
        Assert.Equal(Canonical(TaskData), Canonical(normalized));
    }

    [Theory]
    [InlineData("C=\"5400\"", "C=\"-1\"")]
    [InlineData("C=\"5400\"", "C=\"1.5\"")]
    [InlineData("C=\"5400\"", "C=\"PT1H\"")]
    [InlineData("A=\"2026-05-04T08:00:00+02:00\"", "A=\"2026-05-04 08:00:00\"")]
    [InlineData("A=\"2026-05-04T08:00:00+02:00\"", "A=\"2026-05-04T24:00:00\"")]
    [InlineData("I=\"16925\"", "I=\"65536\"")]
    [InlineData("H=\"21600000\"", "H=\"-1\"")]
    public void An_invalid_time_value_is_reported_and_kept(string valid, string invalid)
    {
        var xml = TaskData.With(valid, invalid);
        var result = TaskDataXml.Read(xml);

        Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue);
        Assert.Equal(Canonical(xml), Canonical(TaskDataXml.WriteToString(result.Root, null, out _)));
    }

    [Fact]
    public void A_negative_time_interval_is_read_as_the_xml_type_allows_it()
    {
        var result = TaskDataXml.Read(TaskData.With("D=\"1000\" E=", "D=\"-1000\" E="));

        // The XML type is signed; the schema's range (0 to 60000) is reported.
        Assert.Equal(IsoXmlDiagnostics.ValueOutOfRange, Assert.Single(result.Diagnostics).Descriptor);
        Assert.Equal(TimeSpan.FromSeconds(-1), result.Root.Tasks[0].DataLogTriggers[0].TimeInterval);
    }

    [Fact]
    public void A_duration_must_be_whole_units_and_not_negative_unless_signed()
    {
        var time = new IsoTime();
        var position = new IsoPosition();
        var trigger = new IsoDataLogTrigger();

        _ = Assert.Throws<ArgumentException>(() => time.Duration = TimeSpan.FromMilliseconds(1500));
        _ = Assert.Throws<ArgumentException>(() => time.Duration = TimeSpan.FromSeconds(-1));
        _ = Assert.Throws<ArgumentException>(() => position.GpsUtcTime = TimeSpan.FromTicks(1));
        _ = Assert.Throws<ArgumentException>(() => trigger.TimeInterval = TimeSpan.FromTicks(5000));
        time.Duration = TimeSpan.FromHours(1);
        position.GpsUtcTime = TimeSpan.FromMilliseconds(1);
        trigger.TimeInterval = TimeSpan.FromMilliseconds(-1);

        Assert.Equal(TimeSpan.FromHours(1), time.Duration);
        Assert.Equal(TimeSpan.FromMilliseconds(-1), trigger.TimeInterval);
    }

    [Fact]
    public void A_gps_date_is_a_utc_date_the_file_can_hold()
    {
        var position = new IsoPosition();
        var epoch = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        _ = Assert.Throws<ArgumentException>(() => position.GpsUtcDate = new DateTime(2026, 5, 4));
        _ = Assert.Throws<ArgumentException>(() => position.GpsUtcDate = new DateTime(2026, 5, 4, 0, 0, 0, DateTimeKind.Local));
        _ = Assert.Throws<ArgumentException>(() => position.GpsUtcDate = new DateTime(2026, 5, 4, 12, 0, 0, DateTimeKind.Utc));
        _ = Assert.Throws<ArgumentException>(() => position.GpsUtcDate = epoch.AddDays(-1));
        _ = Assert.Throws<ArgumentException>(() => position.GpsUtcDate = epoch.AddDays(65536));
        position.GpsUtcDate = epoch.AddDays(65535);

        Assert.Equal(epoch.AddDays(65535), position.GpsUtcDate);
    }

    [Fact]
    public void Writing_version_3_reports_version_4_task_content()
    {
        var root = TaskDataXml.Read(TaskData).Root;
        root.VersionMajor = IsoVersion.V3;
        var task = root.Tasks[0];
        task.ProductAllocations[0].ProductSubType = null;
        task.ProductAllocations[0].TransferMode = IsoTransferMode.Filling;
        TaskDataXml.WriteToString(root, null, out var valid);

        task.Times[0].Type = IsoTimeType.PoweredDown;
        task.ProductAllocations[0].TransferMode = IsoTransferMode.Remainder;
        TaskDataXml.WriteToString(root, null, out var newer);

        Assert.Empty(valid);
        Assert.Equal(2, newer.Count(d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion));
    }

    [Fact]
    public void Writing_version_4_reports_a_value_only_version_3_has()
    {
        var root = TaskDataXml.Read(TaskData).Root;
        root.Tasks[0].Times[0].Type = IsoTimeType.Preparation;
        TaskDataXml.WriteToString(root, null, out var version4);
        root.VersionMajor = IsoVersion.V3;
        root.Tasks[0].ProductAllocations[0].ProductSubType = null;
        root.Tasks[0].ProductAllocations[0].TransferMode = null;
        TaskDataXml.WriteToString(root, null, out var version3);

        var diagnostic = Assert.Single(version4);
        Assert.Equal(IsoXmlDiagnostics.RemovedInVersion, diagnostic.Descriptor);
        Assert.Contains("only up to version 3", diagnostic.Message, StringComparison.Ordinal);
        Assert.Empty(version3);
    }

    [Fact]
    public void Values_beyond_the_schema_range_are_accepted_when_set_and_read_and_reported()
    {
        var time = new IsoTime { Duration = TimeSpan.FromSeconds(4294967295L) };
        var position = new IsoPosition { GpsUtcDate = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(65535) };
        var xml = TaskData.With("C=\"5400\"", "C=\"4294967295\"", "I=\"16925\"", "I=\"65535\"", "D=\"1000\" E=", "D=\"60001\" E=");
        var read = TaskDataXml.Read(xml);
        TaskDataXml.WriteToString(read.Root, null, out var written);

        Assert.Equal(TimeSpan.FromSeconds(4294967295L), time.Duration);
        Assert.NotNull(position.GpsUtcDate);
        Assert.Equal(TimeSpan.FromSeconds(4294967295L), read.Root.Tasks[0].Times[0].Duration);
        Assert.Equal(
            [
                "The value 4294967295 of IsoTime.Duration (TIM.C) is out of range; the schema allows 0 to 4294967294 (seconds)",
                "The value 60001 of IsoDataLogTrigger.TimeInterval (DLT.D) is out of range; the schema allows 0 to 60000 (milliseconds)",
                "The value 65535 of IsoPosition.GpsUtcDate (PTN.I) is out of range; the schema allows 0 to 65534 (days since 1980-01-01)",
            ],
            read.Diagnostics.Select(d => d.Message).OrderBy(m => m, StringComparer.Ordinal));
        Assert.Equal(3, written.Count(d => d.Descriptor == IsoXmlDiagnostics.ValueOutOfRange));
    }

    [Fact]
    public void A_duration_a_time_span_cannot_hold_is_reported_and_kept()
    {
        var xml = TaskData.With("C=\"5400\"", "C=\"922337203686\"");
        var result = TaskDataXml.Read(xml);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(IsoXmlDiagnostics.InvalidAttributeValue, diagnostic.Descriptor);
        Assert.Contains("duration in whole seconds, 0 to 922337203685", diagnostic.Message, StringComparison.Ordinal);
        Assert.Null(result.Root.Tasks[0].Times[0].Duration);
        Assert.Equal(Canonical(xml), Canonical(TaskDataXml.WriteToString(result.Root, null, out _)));
    }

    [Fact]
    public void Reading_a_value_of_another_version_reports_nothing()
    {
        var removed = TaskDataXml.Read(TaskData.With("D=\"4\">", "D=\"3\">"));
        var newer = TaskDataXml.Read(TaskData.With("VersionMajor=\"4\"", "VersionMajor=\"3\"", "D=\"4\">", "D=\"8\">"));

        Assert.Empty(removed.Diagnostics);
        Assert.Equal(IsoTimeType.Preparation, removed.Root.Tasks[0].Times[0].Type);
        Assert.DoesNotContain(newer.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.UndefinedEnumValue);
        Assert.Equal(IsoTimeType.PoweredDown, newer.Root.Tasks[0].Times[0].Type);
    }

    [Fact]
    public void Reserved_position_statuses_are_defined_and_others_are_reported()
    {
        var reserved = TaskDataXml.Read(TaskData.With("D=\"9\"", "D=\"13\""));
        var undefined = TaskDataXml.Read(TaskData.With("D=\"9\"", "D=\"16\""));

        Assert.Empty(reserved.Diagnostics);
        Assert.Single(undefined.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.UndefinedEnumValue);
    }

    [Fact]
    public void A_task_record_built_in_code_round_trips()
    {
        var root = TestModels.CustomerFarmTask();
        var time = new IsoTime
        {
            Start = new IsoDateTime(new DateTime(2026, 5, 4, 6, 0, 0, DateTimeKind.Utc)),
            Duration = TimeSpan.FromMinutes(90),
            Type = IsoTimeType.Effective,
        };
        time.Positions.Add(new IsoPosition
        {
            Latitude = 52.5,
            Longitude = 7.25,
            PositionStatus = IsoPositionStatus.GnssFix,
            GpsUtcTime = TimeSpan.FromHours(6),
            GpsUtcDate = new DateTime(2026, 5, 4, 0, 0, 0, DateTimeKind.Utc),
        });
        root.Tasks[0].Times.Add(time);

        var xml = TaskDataXml.WriteToString(root, null, out var diagnostics);
        var result = TaskDataXml.Read(xml);

        Assert.Empty(diagnostics);
        Assert.Empty(result.Diagnostics);
        Assert.Contains("""<TIM A="2026-05-04T06:00:00Z" C="5400" D="4">""", xml, StringComparison.Ordinal);
        Assert.Contains("""<PTN A="52.5" B="7.25" D="1" H="21600000" I="16925" />""", xml, StringComparison.Ordinal);
        Assert.Equal(time.Start, result.Root.Tasks[0].Times[0].Start);
    }

    [Fact]
    public void Missing_required_attributes_are_reported()
    {
        var xml = Root + Referenced + """<TSK A="TSK1" G="1"><TIM/><CNN/><DLT/></TSK>""" + Presentation + "</ISO11783_TaskData>";

        var result = TaskDataXml.Read(xml);

        Assert.Equal(2 + 4 + 2, result.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute));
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
