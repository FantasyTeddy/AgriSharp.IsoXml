using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>TimeLogs, grids and attached files: the files they reference, and how loading and saving treat them.</summary>
public sealed class FileReferenceTests : IDisposable
{
    private const string Root =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private const string Xml = Root
        + """<AFE A="HANDBOOK.PDF" B="2" C="1234567890123" D="1" F="5"/>"""
        + """<TSK A="TSK1" G="1"><TLG A="TLG00001" B="3" C="1"/><GRD A="52.123456789" B="7.5" C="0.0001" D="0.00015" E="2" F="3" G="GRD00001" I="1"/></TSK>"""
        + "</ISO11783_TaskData>";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "isoxml-refs-tests-" + Guid.NewGuid().ToString("N"));

    public FileReferenceTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Elements_are_read_and_written_back_unchanged()
    {
        var folder = Folder(Xml);

        var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

        var task = Assert.Single(set.TaskData.Tasks);
        var timeLog = Assert.Single(task.TimeLogs);
        Assert.Equal("TLG00001", timeLog.FileName);
        Assert.Equal(IsoTimeLogType.Binary, timeLog.Type);
        var grid = Assert.Single(task.Grids);
        Assert.Equal(52.123456789, grid.MinimumNorthPosition);
        Assert.Equal(0.00015, grid.CellEastSize);
        Assert.Equal(3u, grid.MaximumRow);
        Assert.Equal(IsoGridType.Type1, grid.Type);
        var attached = Assert.Single(set.TaskData.AttachedFiles);
        Assert.Equal(IsoAttachedFilePreserve.PreserveAndReturn, attached.Preserve);

        var store = new MemoryTaskDataStore();
        await set.SaveAsync(store, cancellationToken: Ct);
        Assert.Contains("""<TLG A="TLG00001" B="3" C="1" />""", Text(store), StringComparison.Ordinal);
        Assert.Contains("""<GRD A="52.123456789" B="7.5" C="0.0001" D="0.00015" E="2" F="3" G="GRD00001" I="1" />""", Text(store), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changed_decimal_values_are_rounded_to_nine_digits()
    {
        var set = (await TaskDataSet.LoadAsync(Folder(Xml), cancellationToken: Ct)).TaskDataSet;

        set.TaskData.Tasks[0].Grids[0].MinimumNorthPosition = 48.1234567891234;
        set.TaskData.Tasks[0].Grids[0].CellNorthSize = 1.0 / 3;
        var store = new MemoryTaskDataStore();
        await set.SaveAsync(store, cancellationToken: Ct);

        Assert.Contains("""A="48.123456789" """.TrimEnd(), Text(store), StringComparison.Ordinal);
        var reloaded = (await TaskDataSet.LoadAsync(new MemoryStream(store.GetFile("TASKDATA.XML")), cancellationToken: Ct)).TaskDataSet;
        Assert.Equal(1.0 / 3, reloaded.TaskData.Tasks[0].Grids[0].CellNorthSize);
    }

    [Theory]
    [InlineData(52.5, 9, "52.5")]
    [InlineData(7.0, 9, "7")]
    [InlineData(0.0000000005, 9, "0.000000001")]
    [InlineData(-0.0000000004, 9, "0")]
    [InlineData(-12.3456789012, 9, "-12.345678901")]
    [InlineData(2.5, 0, "3")]
    [InlineData(123456789.123456789, 9, "123456789.123457")]
    [InlineData(0.1, 17, "0.1")]
    [InlineData(0.1, -1, "0.1")]
    [InlineData(0.00009, -1, "0.00009")]
    [InlineData(-1.5e-5, -1, "-0.000015")]
    [InlineData(1e21, -1, "1000000000000000000000")]
    [InlineData(1.25e-7, 9, "0.000000125")]
    public void Decimal_values_are_formatted_with_at_most_their_fraction_digits(double value, int digits, string expected) =>
        Assert.Equal(expected, Serialization.ValueFormat.Format(value, digits));

    [Fact]
    public async Task Single_xml_brings_the_files_it_references()
    {
        var folder = Folder(Xml, "readme.txt", "other.bin");
        File.Move(Path.Combine(folder, "TLG00001.BIN"), Path.Combine(folder, "tlg00001.bin"));

        var result = await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct);

        Assert.Equal(
            ["GRD00001.BIN", "HANDBOOK.PDF", "TLG00001.XML", "tlg00001.bin"],
            result.TaskDataSet.Files.Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal));
        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX5008", warning.Code);
        Assert.StartsWith("2 file(s)", warning.Message, StringComparison.Ordinal);

        var zip = Path.Combine(_root, "copy.zip");
        await result.TaskDataSet.SaveAsync(zip, cancellationToken: Ct);
        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(5, archive.Entries.Count);
    }

    [Fact]
    public async Task Missing_referenced_file_is_an_error_at_load_and_on_every_save()
    {
        var folder = Folder(Xml);
        File.Delete(Path.Combine(folder, "GRD00001.BIN"));

        var result = await TaskDataSet.LoadAsync(folder, cancellationToken: Ct);

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX5013", error.Code);
        Assert.Contains("GRD00001.BIN", error.Message, StringComparison.Ordinal);
        Assert.Equal("ISO11783_TaskData/TSK[0]/GRD[0]", error.Location.ElementPath);
        var save = await result.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);
        Assert.Equal("ISOX5013", Assert.Single(save.Diagnostics).Code);
        _ = await Assert.ThrowsAsync<IsoXmlDiagnosticsException>(
            () => result.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Strict = true }, Ct));
    }

    [Fact]
    public async Task Removing_a_referenced_file_makes_saving_report_it()
    {
        var set = (await TaskDataSet.LoadAsync(Folder(Xml), cancellationToken: Ct)).TaskDataSet;

        Assert.True(set.Files.Remove("TLG00001.XML"));
        var result = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Contains("TLG00001.XML", Assert.Single(result.Diagnostics, d => d.Code == "ISOX5013").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stated_lengths_are_checked_at_load_and_corrected_on_save()
    {
        var folder = Folder(Xml);
        File.WriteAllText(Path.Combine(folder, "TLG00001.BIN"), "12345");

        var result = await TaskDataSet.LoadAsync(folder, cancellationToken: Ct);

        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal("ISOX5014", warning.Code);
        Assert.Contains("'TLG00001.BIN'", warning.Message, StringComparison.Ordinal);

        var set = result.TaskDataSet;
        set.Files.Set("HANDBOOK.PDF", new byte[42]);
        var store = new MemoryTaskDataStore();
        var saved = await set.SaveAsync(store, cancellationToken: Ct);

        Assert.Empty(saved.Diagnostics);
        Assert.Equal(5u, set.TaskData.Tasks[0].TimeLogs[0].FileLength);
        Assert.Equal(42u, set.TaskData.AttachedFiles[0].FileLength);
        Assert.Null(set.TaskData.Tasks[0].Grids[0].FileLength);
        Assert.Contains("""<TLG A="TLG00001" B="5" C="1" />""", Text(store), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../SECRET.BIN")]
    [InlineData("TASKDATA.XML")]
    public async Task Unusable_reference_never_matches_a_file(string name)
    {
        var xml = Root + $"""<AFE A="{name}" B="1" C="1" D="1"/>""" + "</ISO11783_TaskData>";
        File.WriteAllText(Path.Combine(_root, "SECRET.BIN"), "secret");
        var folder = Folder(xml);

        var result = await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct);

        Assert.Empty(result.TaskDataSet.Files);
        Assert.Contains(result.Diagnostics, d => d.Code == "ISOX5013");
    }

    [Fact]
    public async Task Attached_file_is_not_defined_in_version_3()
    {
        var set = (await TaskDataSet.LoadAsync(Folder(Xml), cancellationToken: Ct)).TaskDataSet;
        set.TaskData.VersionMajor = IsoVersion.V3;

        var result = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Contains(result.Diagnostics, d => d.Code == "ISOX1006" && d.Message.Contains("AFE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Numbers_are_read_by_their_xsd_type()
    {
        var xml = With(Xml, """A="52.123456789" B="7.5" C="0.0001" """, """A="5.2E1" B=" 7.5" C="1E-4" """);

        var result = await TaskDataSet.LoadAsync(Folder(xml), cancellationToken: Ct);

        var grid = result.TaskDataSet.TaskData.Tasks[0].Grids[0];
        Assert.Equal(0.0001, grid.CellNorthSize);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Code == "ISOX1001"));
        var store = new MemoryTaskDataStore();
        await result.TaskDataSet.SaveAsync(store, new SaveOptions { Normalize = true }, Ct);
        Assert.Contains("""A="5.2E1" B=" 7.5" C="0.0001" """.TrimEnd(), Text(store), StringComparison.Ordinal);
    }

    [Fact]
    public void Infinite_and_nan_values_are_rejected()
    {
        var grid = new IsoGrid();

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => grid.CellNorthSize = double.NaN);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => grid.MinimumEastPosition = double.PositiveInfinity);
    }

    [Fact]
    public async Task Element_without_file_name_references_nothing()
    {
        var xml = With(Xml, """<TLG A="TLG00001" B="3" C="1"/>""", """<TLG C="1"/>""");

        var result = await TaskDataSet.LoadAsync(Folder(xml), cancellationToken: Ct);

        Assert.DoesNotContain(result.Diagnostics, d => d.Code == "ISOX5013");
    }

    [Fact]
    public async Task Reference_and_attached_file_may_name_the_same_file()
    {
        var xml = With(Xml, """<AFE A="HANDBOOK.PDF" B="2" C="1234567890123" D="1" F="5"/>""", """<AFE A="TLG00001.BIN" B="2" C="1" D="1" F="9"/>""");
        var folder = Folder(xml);
        File.Delete(Path.Combine(folder, "HANDBOOK.PDF"));

        var result = await TaskDataSet.LoadAsync(Path.Combine(folder, "TASKDATA.XML"), cancellationToken: Ct);
        await result.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        Assert.Equal(3, result.TaskDataSet.Files.Count);
        Assert.Equal(3u, result.TaskDataSet.TaskData.AttachedFiles[0].FileLength);
    }

    /// <summary>A folder with the XML as TASKDATA.XML, the files it references, and further files.</summary>
    private string Folder(string xml, params string[] others)
    {
        var folder = Path.Combine(_root, "set-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "TASKDATA.XML"), xml);
        File.WriteAllText(Path.Combine(folder, "HANDBOOK.PDF"), "links");
        File.WriteAllText(Path.Combine(folder, "TLG00001.XML"), "<TIM/>");
        File.WriteAllText(Path.Combine(folder, "TLG00001.BIN"), "abc");
        File.WriteAllText(Path.Combine(folder, "GRD00001.BIN"), "grid!");
        foreach (var other in others)
        {
            File.WriteAllText(Path.Combine(folder, other), "x");
        }

        return folder;
    }

    /// <summary>The XML with one part replaced; the part must occur.</summary>
    private static string With(string xml, string part, string replacement)
    {
        Assert.Contains(part, xml, StringComparison.Ordinal);
        return new StringBuilder(xml).Replace(part, replacement).ToString();
    }

    private static string Text(MemoryTaskDataStore store) => Encoding.UTF8.GetString(store.GetFile("TASKDATA.XML"));
}
