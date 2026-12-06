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

/// <summary>Device descriptions (DVC with DET, DOR, DPD, DPT and DVP) and their value types.</summary>
public sealed class DeviceTests
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="2">""";

    private const string Device =
        """
        <DVC A="DVC1" B="Sprayer" C="2.1" D="A00084000E2A9B12" E="SN-7" F="31303030303030" G="FF656E00000000">
          <DET A="DET1" B="1" C="1" D="Sprayer" E="0" F="0"><DOR A="10"/><DOR A="20"/></DET>
          <DET A="DET2" B="2" C="4" D="Section 1" E="1" F="1"><DOR A="11"/></DET>
          <DPT A="20" B="0043" C="-24000" D="Width" E="30"/>
          <DPD A="10" B="0074" C="3" D="9" E="Total area" F="30"/>
          <DPD A="11" B="00A1" C="0" D="8"/>
          <DVP A="30" B="-5" C="0.001" D="2" E="m"/>
        </DVC>
        """;

    private static readonly string TaskData = Root + Device + "</ISO11783_TaskData>";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_device_is_read_with_typed_values()
    {
        var result = TaskDataXml.Read(TaskData);

        Assert.Empty(result.Diagnostics);
        var device = Assert.Single(result.Root.Devices);
        Assert.Equal(new IsoId("DVC", 1), device.Id);
        Assert.Equal("Sprayer", device.Designator);
        Assert.Equal("2.1", device.SoftwareVersion);
        Assert.Equal(new IsoName(0xA00084000E2A9B12), device.ClientName);
        Assert.Equal("SN-7", device.SerialNumber);
        Assert.Equal(IsoStructureLabel.Parse("31303030303030"), device.StructureLabel);
        Assert.Equal([0xFF, 0x65, 0x6E, 0, 0, 0, 0], device.LocalizationLabel.ToArray());

        Assert.Equal([1, 2], device.Elements.Select(e => (int)e.ObjectId));
        var section = device.Elements[1];
        Assert.Equal(IsoDeviceElementType.Section, section.Type);
        Assert.Equal("Section 1", section.Designator);
        Assert.Equal((ushort)1, section.Number);
        Assert.Equal((ushort)1, section.ParentObjectId);
        Assert.Equal([10, 20], device.Elements[0].ObjectReferences.Select(r => (int)r.ObjectId));

        var property = Assert.Single(device.Properties);
        Assert.Equal(new IsoDdi(0x0043), property.Ddi);
        Assert.Equal(-24000, property.Value);
        Assert.Equal((ushort)30, property.ValuePresentationObjectId);

        var total = device.ProcessData[0];
        Assert.Equal(new IsoDdi(0x0074), total.Ddi);
        Assert.Equal(IsoProcessDataProperties.DefaultSet | IsoProcessDataProperties.Settable, total.Properties);
        Assert.Equal(IsoTriggerMethods.TimeInterval | IsoTriggerMethods.OnChange, total.TriggerMethods);
        Assert.Equal("Total area", total.Designator);
        Assert.Equal(IsoProcessDataProperties.None, device.ProcessData[1].Properties);
        Assert.Null(device.ProcessData[1].ValuePresentationObjectId);

        var presentation = Assert.Single(device.ValuePresentations);
        Assert.Equal(-5, presentation.Offset);
        Assert.Equal(0.001, presentation.Scale);
        Assert.Equal((byte)2, presentation.NumberOfDecimals);
        Assert.Equal("m", presentation.UnitDesignator);
    }

    [Fact]
    public void A_device_round_trips_unchanged()
    {
        var root = TaskDataXml.Read(TaskData).Root;

        var output = TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(Canonical(TaskData), Canonical(output));
    }

    [Fact]
    public void Lower_case_hexadecimal_is_kept_unless_normalized()
    {
        var xml = TaskData.With("A00084000E2A9B12", "a00084000e2a9b12", "B=\"0074\"", "B=\"00a1\"", "G=\"FF656E00000000\"", "G=\"ff656e00000000\"");
        var result = TaskDataXml.Read(xml);

        var kept = TaskDataXml.WriteToString(result.Root, null, out _);
        var normalized = TaskDataXml.WriteToString(result.Root, new XmlWriteOptions(Normalize: true), out _);

        Assert.Empty(result.Diagnostics);
        Assert.Equal(new IsoName(0xA00084000E2A9B12), result.Root.Devices[0].ClientName);
        Assert.Equal(Canonical(xml), Canonical(kept));
        Assert.Contains("D=\"A00084000E2A9B12\"", normalized, StringComparison.Ordinal);
        Assert.Contains("G=\"FF656E00000000\"", normalized, StringComparison.Ordinal);
        Assert.Contains("B=\"00A1\" C=\"3\"", normalized, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_hexadecimal_values_are_reported_and_kept()
    {
        var xml = TaskData.With("D=\"A00084000E2A9B12\"", "D=\"A00084\"", "F=\"31303030303030\"", "F=\"FF303030303030\"", "B=\"0043\"", "B=\"43\"");
        var result = TaskDataXml.Read(xml);

        Assert.Equal(3, result.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue));
        Assert.Equal(Canonical(xml), Canonical(TaskDataXml.WriteToString(result.Root, null, out _)));
    }

    [Fact]
    public void A_scale_is_a_decimal_without_exponent()
    {
        var result = TaskDataXml.Read(TaskData.With("C=\"0.001\"", "C=\"1E-9\""));

        Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue);
        Assert.Equal(0, result.Root.Devices[0].ValuePresentations[0].Scale);
    }

    [Fact]
    public void Undefined_bits_are_reported_and_kept()
    {
        var xml = TaskData.With("C=\"3\" D=\"9\"", "C=\"8\" D=\"32\"");
        var result = TaskDataXml.Read(xml);

        var data = result.Root.Devices[0].ProcessData[0];
        Assert.Equal(2, result.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.UndefinedEnumValue));
        Assert.Equal((IsoProcessDataProperties)8, data.Properties);
        Assert.Equal((IsoTriggerMethods)32, data.TriggerMethods);
    }

    [Fact]
    public void Writing_version_3_reports_version_4_device_content()
    {
        var root = TaskDataXml.Read(TaskData).Root;
        root.VersionMajor = IsoVersion.V3;
        var device = root.Devices[0];
        device.ProcessData[0].Properties |= IsoProcessDataProperties.ControlSource;

        TaskDataXml.WriteToString(root, null, out var withControlSource);
        device.ProcessData[0].Properties = IsoProcessDataProperties.Settable;
        device.StructureLabel = IsoStructureLabel.Parse("3130303030303031");
        TaskDataXml.WriteToString(root, null, out var withLongLabel);
        device.StructureLabel = IsoStructureLabel.Parse("31303030303030");
        TaskDataXml.WriteToString(root, null, out var valid);

        Assert.Single(withControlSource, d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion);
        Assert.Single(withLongLabel, d => d.Descriptor == IsoXmlDiagnostics.NotDefinedInVersion);
        Assert.Empty(valid);
    }

    [Fact]
    public void A_device_built_in_code_round_trips()
    {
        var root = TestModels.CustomerFarmTask();
        var device = new IsoDevice
        {
            Id = new IsoId("DVC", 1),
            ClientName = new IsoName(0x2002800000000000),
            StructureLabel = new IsoStructureLabel([1, 2, 3, 4, 5, 6, 7, 8]),
            LocalizationLabel = new IsoLocalizationLabel([0xFF, 0x64, 0x65, 0, 0, 0, 0]),
        };
        device.Elements.Add(new IsoDeviceElement
        {
            Id = new IsoId("DET", 1),
            ObjectId = 1,
            Type = IsoDeviceElementType.Device,
            Number = 0,
            ParentObjectId = 0,
        });
        device.ProcessData.Add(new IsoDeviceProcessData
        {
            ObjectId = 2,
            Ddi = new IsoDdi(0x0074),
            Properties = IsoProcessDataProperties.DefaultSet,
            TriggerMethods = IsoTriggerMethods.Total,
        });
        device.ValuePresentations.Add(new IsoDeviceValuePresentation { ObjectId = 3, Offset = 0, Scale = 0.000000001, NumberOfDecimals = 0 });
        root.Devices.Add(device);

        var xml = TaskDataXml.WriteToString(root, null, out var diagnostics);
        var result = TaskDataXml.Read(xml);

        Assert.Empty(diagnostics);
        Assert.Empty(result.Diagnostics);
        Assert.Contains("""<DVC A="DVC1" D="2002800000000000" F="0102030405060708" G="FF646500000000">""", xml, StringComparison.Ordinal);
        Assert.Contains("""<DPD A="2" B="0074" C="1" D="16" />""", xml, StringComparison.Ordinal);
        Assert.Contains("""<DVP A="3" B="0" C="0.000000001" D="0" />""", xml, StringComparison.Ordinal);
        Assert.Equal(device.StructureLabel, result.Root.Devices[0].StructureLabel);
    }

    [Fact]
    public void An_empty_label_is_a_missing_attribute()
    {
        var root = TaskDataXml.Read(TaskData).Root;
        root.Devices[0].LocalizationLabel = default;

        var xml = TaskDataXml.WriteToString(root, null, out var diagnostics);

        Assert.Single(diagnostics, d => d.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute);
        Assert.DoesNotContain("G=", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Devices_in_an_external_file_are_read_and_written_back()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(Root + """<XFR A="DVC00001" B="1"/></ISO11783_TaskData>"""));
        store.SetFile("DVC00001.XML", Encoding.UTF8.GetBytes("<XFC>" + Device + "</XFC>"));

        var result = await TaskDataSet.LoadAsync(store, cancellationToken: Ct);
        var target = new MemoryTaskDataStore();
        await result.TaskDataSet.SaveAsync(target, cancellationToken: Ct);

        Assert.Empty(result.Diagnostics);
        Assert.Equal("Sprayer", Assert.Single(result.TaskDataSet.TaskData.Devices).Designator);
        Assert.Contains("<DPD A=\"10\"", Encoding.UTF8.GetString(target.GetFile("DVC00001.XML")!), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2002800000000000", false, 2, 0, 1, 128, 0, 0, 0, 0)]
    [InlineData("FFFEFFFFFFFFFFFF", true, 7, 15, 127, 255, 31, 7, 2047, 0x1FFFFF)]
    public void A_name_is_decoded_into_its_fields(
        string text, bool selfConfigurable, int industryGroup, int deviceClassInstance, int deviceClass, int function,
        int functionInstance, int ecuInstance, int manufacturer, int identity)
    {
        // Examples from isoxml-go's tests: a tractor's primary ECU, and every field set to all ones.
        var name = IsoName.Parse(text);

        Assert.Equal(selfConfigurable, name.SelfConfigurableAddress);
        Assert.Equal(industryGroup, name.IndustryGroup);
        Assert.Equal(deviceClassInstance, name.DeviceClassInstance);
        Assert.Equal(deviceClass, name.DeviceClass);
        Assert.Equal(function, name.Function);
        Assert.Equal(functionInstance, name.FunctionInstance);
        Assert.Equal(ecuInstance, name.EcuInstance);
        Assert.Equal(manufacturer, name.ManufacturerCode);
        Assert.Equal(identity, (int)name.IdentityNumber);
        Assert.Equal(text, name.ToString());
        Assert.Equal(name, IsoName.Parse(text.ToLowerInvariant()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2002800000")]
    [InlineData("20028000000000000")]
    [InlineData("200280000000000G")]
    [InlineData("+002800000000000")]
    public void Other_text_is_not_a_name(string? text)
    {
        Assert.False(IsoName.TryParse(text, out _));
    }

    [Theory]
    [InlineData("31303030303030", true)]
    [InlineData("313131313131313131313131313131313131313131313131313131313131313131313131313131", true)] // 39 bytes
    [InlineData("31313131313131313131313131313131313131313131313131313131313131313131313131313131", false)] // 40 bytes
    [InlineData("313030303030", false)]                // 6 bytes
    [InlineData("31303030303046", true)]
    [InlineData("313030303030FF", false)]              // FF among the first seven bytes
    [InlineData("31303030303030FF", true)]             // FF after them
    [InlineData("3130303030303", false)]               // odd number of digits
    public void A_structure_label_has_7_to_39_bytes(string text, bool valid)
    {
        Assert.Equal(valid, IsoStructureLabel.TryParse(text, out var label));
        if (valid)
        {
            Assert.Equal(text.Length / 2, label.Length);
            Assert.Equal(text, label.ToString());
        }
    }

    [Theory]
    [InlineData("FF656E00000000", true)]
    [InlineData("ff656e00000000", true)]
    [InlineData("FE656E00000000", false)]              // not FF first
    [InlineData("FF656EFF000000", false)]              // FF later
    [InlineData("FF656E000000", false)]                // 6 bytes
    [InlineData("FF656E0000000000", false)]            // 8 bytes
    public void A_localization_label_is_FF_and_six_other_bytes(string text, bool valid)
    {
        Assert.Equal(valid, IsoLocalizationLabel.TryParse(text, out _));
    }

    [Fact]
    public void Labels_compare_by_bytes_and_copy_them()
    {
        var bytes = new byte[] { 1, 2, 3, 4, 5, 6, 7 };
        var label = new IsoStructureLabel(bytes);
        bytes[0] = 9;

        Assert.Equal(IsoStructureLabel.Parse("01020304050607"), label);
        Assert.Equal(IsoStructureLabel.Parse("01020304050607").GetHashCode(), label.GetHashCode());
        Assert.NotEqual(IsoStructureLabel.Parse("01020304050608"), label);
        Assert.Equal(0, default(IsoStructureLabel).Length);
        Assert.NotEqual(default, label);
        _ = Assert.Throws<ArgumentException>(() => new IsoLocalizationLabel(bytes));
        _ = Assert.Throws<FormatException>(() => IsoLocalizationLabel.Parse("FF"));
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
