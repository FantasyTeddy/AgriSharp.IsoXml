using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

/// <summary>The DDI data dictionary and the isobus.net export reader.</summary>
/// <remarks>The export below is synthetic: the layout of the isobus.net export, with invented entries.</remarks>
public sealed class DdiDictionaryTests
{
    private const string Export =
        """
        Snap-shot of a test data base
        Version: 2099010101
        Synthetic test data in the layout of the isobus.net export.


        DD Entity: 1 Test Rate
        Definition: A rate for tests.
        Comment: First line of the comment.
        Second line of the comment.
        Typically used by Device Classes:
        4 - Seeders
        6 - Sprayers
        Unit: mm³/m² - Capacity per area unit
        Resolution: 0,01
        SAE SPN: not specified
        CANBus Range: 0 - 2147483647
        Display Range: 0,00 - 21474836,47
        Submit by: Test
        Submit Date: 2099-01-01
        Submit Company: 0 - Test
        Revision Number: 1
        Current Status: ISO-Published
        Status Date: 2099-01-02
        Status Comments:
        Attachments:
        none



        DD Entity: 2 Test Position
        Definition: A position for tests.

        Unit: degrees (inside the definition)
        Comment:
        Typically used by Device Classes:
        Not Assigned
        Unit: ° - Angle
        Resolution: 1,0E-7
        SAE SPN:
        CANBus Range: -2147483648 - 2147483647
        Display Range: -214,7483648 - 214,7483647
        Submit by: Test
        Submit Date:
        Submit Company: 0 - Test
        Revision Number: 2
        Current Status: New Request Submitted
        Status Date:
        Status Comments:
        Attachments:
        none



        DD Entity: 3 Test Flags
        Definition: Flags for tests.
        Comment:
        Typically used by Device Classes:
        0 - Non-specific system
        Unit: n.a. -
        Resolution: 1
        SAE SPN:
        CANBus Range: 0x00000000 - 0xFFFFFFFF
        Display Range: 0x00000000 - 0xFFFFFFFF
        Submit by: Test
        Submit Date:
        Submit Company: 0 - Test
        Revision Number: 1
        Current Status: Published
        Status Date:
        Status Comments:
        Attachments:
        none



        DD Entity: 57344 65534 Proprietary DDI Range
        Definition: Manufacturer proprietary definitions
        Comment:
        Typically used by Device Classes:
        Not Assigned
        Unit: n.a. -
        Resolution: 0
        SAE SPN:
        CANBus Range:  -
        Display Range:  -
        Submit by:
        Submit Date:
        Submit Company: 0 - Reserved
        Revision Number: 1
        Current Status:
        Status Date:
        Status Comments:
        Attachments:
        none



        DD Entity: 65535 Reserved
        Definition: Reserved
        Comment:
        Typically used by Device Classes:
        Not Assigned
        Unit: n.a. -
        Resolution: 0
        SAE SPN:
        CANBus Range:  -
        Display Range:  -
        Submit by:
        Submit Date:
        Submit Company: 0 - Reserved
        Revision Number: 1
        Current Status:
        Status Date:
        Status Comments:
        Attachments:
        none
        """;

    // The export with LF line endings, whatever the line endings of this source file.
    private static readonly string Lf = Export.With("\r\n", "\n");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_export_is_read_into_entries()
    {
        var result = await Load(Export);

        Assert.Empty(result.Diagnostics);
        var ddis = result.Dictionary;
        Assert.Equal("2099010101", ddis.Version);
        Assert.Equal([1, 2, 3, 0xFFFF], ddis.Entries.Select(e => (int)e.Ddi.Value));

        var rate = ddis.Find(new IsoDdi(1))!;
        Assert.Equal("Test Rate", rate.Name);
        Assert.Equal("A rate for tests.", rate.Definition);
        Assert.Equal("First line of the comment.\nSecond line of the comment.", rate.Comment);
        Assert.Equal("mm³/m²", rate.UnitSymbol);
        Assert.Equal("Capacity per area unit", rate.UnitName);
        Assert.Equal(0.01, rate.Resolution);
        Assert.Equal(0, rate.RawMinimum);
        Assert.Equal(2147483647, rate.RawMaximum);
        Assert.Equal(["4 - Seeders", "6 - Sprayers"], rate.DeviceClasses.Select(c => c.ToString()));
        Assert.Equal(6, rate.DeviceClasses[1].Number);
        Assert.Equal("ISO-Published", rate.Status);
    }

    [Fact]
    public async Task Field_names_inside_text_stay_text()
    {
        var position = (await Load(Export)).Dictionary.Find(new IsoDdi(2))!;

        Assert.Equal("A position for tests.\n\nUnit: degrees (inside the definition)", position.Definition);
        Assert.Null(position.Comment);
        Assert.Equal("°", position.UnitSymbol);
        Assert.Equal("Angle", position.UnitName);
        Assert.Equal(1e-7, position.Resolution);
        Assert.Equal(int.MinValue, position.RawMinimum);
        Assert.Empty(position.DeviceClasses);
        Assert.Equal("New Request Submitted", position.Status);
    }

    [Fact]
    public async Task Hexadecimal_ranges_and_units_without_name_are_read()
    {
        var flags = (await Load(Export)).Dictionary.Find(new IsoDdi(3))!;

        Assert.Equal(0, flags.RawMinimum);
        Assert.Equal(0xFFFFFFFF, flags.RawMaximum);
        Assert.Equal("n.a.", flags.UnitSymbol);
        Assert.Null(flags.UnitName);
        Assert.Equal("0 - Non-specific system", Assert.Single(flags.DeviceClasses).ToString());
    }

    [Fact]
    public async Task Proprietary_and_reserved_ddis_are_not_answered()
    {
        var ddis = (await Load(Export)).Dictionary;

        Assert.Null(ddis.Find(new IsoDdi(0xE000)));
        Assert.Null(ddis.Find(new IsoDdi(0xFFFF)));                   // listed, but reserved
        Assert.Null(ddis.Find(new IsoDdi(4)));                        // not listed
        Assert.DoesNotContain(ddis.Entries, e => e.Ddi.Value == 0xE000);
    }

    [Fact]
    public async Task Unreadable_parts_are_reported_and_left_out()
    {
        var export = Lf.With(
            "Resolution: 0,01", "Resolution: abc",
            "CANBus Range: 0x00000000 - 0xFFFFFFFF", "CANBus Range: zero - max",
            "DD Entity: 2 Test Position", "DD Entity: x Test Position",
            "4 - Seeders", "Seeders");
        export = export.With("DD Entity: 3 Test Flags", "DD Entity: 1 Test Flags");

        var result = await Load(export);

        Assert.Equal(
            [
                "(6): warning ISOX6001: DD Entity 1: the value 'Seeders' of the field 'Typically used by Device Classes' cannot be read; it is left empty",
                "(6): warning ISOX6001: DD Entity 1: the value 'abc' of the field 'Resolution' cannot be read; it is left empty",
                "(30): warning ISOX6002: The entry 'DD Entity: x Test Position' has no readable DDI number; it is skipped",
                "(54): warning ISOX6003: DD Entity 1 appears more than once; the first entry is used",
            ],
            result.Diagnostics.Select(d => d.ToString()));
        var rate = result.Dictionary.Find(new IsoDdi(1))!;
        Assert.Null(rate.Resolution);
        Assert.Equal("Test Rate", rate.Name);
        Assert.Single(rate.DeviceClasses);
    }

    [Fact]
    public async Task A_missing_field_name_is_reported()
    {
        var result = await Load(Lf.With("Typically used by Device Classes:\n4 - Seeders", "Device classes:\n4 - Seeders"));

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX6004", diagnostic.Code);
        Assert.Equal("DD Entity 1: the field 'Typically used by Device Classes' is missing; the fields from 'Comment' on are left empty", diagnostic.Message);
        var rate = result.Dictionary.Find(new IsoDdi(1))!;
        Assert.Equal("A rate for tests.", rate.Definition);
        Assert.Null(rate.Comment);                                     // its text runs on into the following fields
        Assert.Null(rate.UnitSymbol);
        Assert.Null(rate.Resolution);
        Assert.Null(rate.Status);
        Assert.Equal("Test Position", result.Dictionary.Find(new IsoDdi(2))!.Name);
    }

    [Theory]
    [InlineData("0x0 - 0xFFFFFFFFFFFFFFFF")]
    [InlineData("0x80000000 - 0x7FFFFFFF")]
    [InlineData("10 - 0")]
    public async Task Ranges_that_do_not_fit_are_reported(string range)
    {
        var result = await Load(Lf.With("CANBus Range: 0x00000000 - 0xFFFFFFFF", "CANBus Range: " + range));

        Assert.Equal("DD Entity 3: the value '" + range + "' of the field 'CANBus Range' cannot be read; it is left empty", Assert.Single(result.Diagnostics).Message);
        var flags = result.Dictionary.Find(new IsoDdi(3))!;
        Assert.Null(flags.RawMinimum);
        Assert.Null(flags.RawMaximum);
    }

    [Fact]
    public async Task A_resolution_that_is_not_a_number_is_reported()
    {
        var result = await Load(Lf.With("Resolution: 0,01", "Resolution: NaN"));

        Assert.Equal("DD Entity 1: the value 'NaN' of the field 'Resolution' cannot be read; it is left empty", Assert.Single(result.Diagnostics).Message);
        Assert.Null(result.Dictionary.Find(new IsoDdi(1))!.Resolution);
    }

    [Fact]
    public async Task Line_ends_and_a_byte_order_mark_do_not_matter()
    {
        // The export uses CRLF inside some texts and LF elsewhere.
        var text = Lf.With("First line of the comment.\n", "First line of the comment.\r\n", "Test Rate\n", "Test Rate\r\n");
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();
        using var stream = new MemoryStream(bytes);

        var result = await DdiDictionary.LoadIsobusNetExportAsync(stream, Ct);

        Assert.Empty(result.Diagnostics);
        var rate = result.Dictionary.Find(new IsoDdi(1))!;
        Assert.Equal("Test Rate", rate.Name);
        Assert.Equal("First line of the comment.\nSecond line of the comment.", rate.Comment);
        Assert.Equal("mm³/m²", rate.UnitSymbol);
    }

    [Fact]
    public async Task An_export_without_version_has_none()
    {
        var result = await Load(Lf.With("Version: 2099010101\n", ""));

        Assert.Null(result.Dictionary.Version);
        Assert.Equal(4, result.Dictionary.Entries.Count);
    }

    [Fact]
    public async Task Loading_can_be_cancelled()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Lf));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DdiDictionary.LoadIsobusNetExportAsync(stream, cancellation.Token));
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void A_resolution_that_is_not_a_finite_number_is_refused(double resolution)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new DdiEntry(new IsoDdi(1), "Rate") { Resolution = resolution });
        Assert.Equal(0.0, new DdiEntry(new IsoDdi(1), "Rate") { Resolution = 0 }.Resolution);
    }

    [Fact]
    public void An_entry_keeps_a_copy_of_its_device_classes()
    {
        var classes = new System.Collections.Generic.List<DdiDeviceClass> { new(6, "Sprayers") };
        var entry = new DdiEntry(new IsoDdi(1), "Rate") { DeviceClasses = classes };

        classes.Clear();

        Assert.Equal("6 - Sprayers", Assert.Single(entry.DeviceClasses).ToString());
        _ = Assert.Throws<ArgumentNullException>(() => new DdiEntry(new IsoDdi(1), "Rate") { DeviceClasses = null! });
        _ = Assert.Throws<ArgumentException>(() => new DdiEntry(new IsoDdi(1), "Rate") { DeviceClasses = [null!] });
    }

    [Fact]
    public async Task An_entry_without_field_names_keeps_only_its_name()
    {
        var result = await Load(Lf.With("Definition: A rate for tests.", "Meaning: A rate for tests."));

        Assert.Equal(
            "DD Entity 1: the field 'Definition' is missing; the fields from 'Definition' on are left empty",
            Assert.Single(result.Diagnostics).Message);
        var rate = result.Dictionary.Find(new IsoDdi(1))!;
        Assert.Equal("Test Rate", rate.Name);
        Assert.Null(rate.Definition);
        Assert.Null(rate.Status);
        Assert.Empty(rate.DeviceClasses);
    }

    [Fact]
    public async Task A_file_without_entries_is_not_an_export()
    {
        await Assert.ThrowsAsync<IsoXmlFormatException>(() => Load("Version: 1\nno entries here\n"));
    }

    [Fact]
    public void A_scaled_value_is_the_raw_value_times_the_resolution()
    {
        var rate = new DdiEntry(new IsoDdi(1), "Rate") { Resolution = 0.01 };
        var none = new DdiEntry(new IsoDdi(2), "No value") { Resolution = 0 };

        Assert.Equal(2.5, rate.GetScaledValue(250)!.Value, 12);
        Assert.Null(none.GetScaledValue(250));
        Assert.Null(new DdiEntry(new IsoDdi(3), "Unknown").GetScaledValue(250));
        Assert.Equal("0001 Rate", rate.ToString());
    }

    [Fact]
    public async Task Dictionaries_combine_and_proprietary_ddis_can_depend_on_the_device()
    {
        var standard = (await Load(Export)).Dictionary;
        var vendor = new VendorDdis();
        var ddis = DdiDictionary.Combine(standard, vendor);
        var ours = new IsoDevice { ClientName = new IsoName(123UL << 21) };
        var theirs = new IsoDevice { ClientName = new IsoName(456UL << 21) };

        Assert.Equal("Test Rate", ddis.Find(new IsoDdi(1))!.Name);
        Assert.Equal("Vendor value", ddis.Find(new IsoDdi(0xE001), ours)!.Name);
        Assert.Null(ddis.Find(new IsoDdi(0xE001), theirs));
        Assert.Null(ddis.Find(new IsoDdi(0xE001)));
        Assert.Null(DdiDictionary.Combine().Find(new IsoDdi(1)));
        _ = Assert.Throws<ArgumentNullException>(() => DdiDictionary.Combine(standard, null!));
    }

    [Theory]
    [InlineData(0xDFFF, false, false)]
    [InlineData(0xE000, true, false)]
    [InlineData(0xFFFE, true, false)]
    [InlineData(0xFFFF, false, true)]
    public void Proprietary_and_reserved_ranges(int value, bool proprietary, bool reserved)
    {
        var ddi = new IsoDdi((ushort)value);

        Assert.Equal(proprietary, ddi.IsProprietary);
        Assert.Equal(reserved, ddi.IsReserved);
    }

    private static async Task<DdiLoadResult> Load(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text.With("\r\n", "\n")));
        return await DdiDictionary.LoadIsobusNetExportAsync(stream, Ct);
    }

    private sealed class VendorDdis : IDdiDictionary
    {
        public DdiEntry? Find(IsoDdi ddi, IsoDevice? device = null) =>
            ddi.Value == 0xE001 && device?.ClientName.ManufacturerCode == 123 ? new DdiEntry(ddi, "Vendor value") : null;
    }
}
