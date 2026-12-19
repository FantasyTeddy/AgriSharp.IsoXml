using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests.RealWorld;

/// <summary>
/// Public task data sets from other projects (see <c>manifest.tsv</c>): each loads or is refused, survives a save and a
/// reload, gives its TimeLogs, grids and points, and gives exactly the outcomes listed and explained for it in
/// <c>expected.txt</c>.
/// </summary>
/// <remarks>
/// To review changed outcomes, set the environment variable <c>AGRISHARP_WRITE_ACTUAL</c> to a folder: each set writes
/// its block there, with the reasons of lines that did not change and <c>TODO</c> for new lines; the files together, in
/// name order, are a candidate <c>expected.txt</c>. A <c>TODO</c> reason fails the test until it is replaced.
/// </remarks>
public sealed class RealWorldTests
{
    /// <summary>The most differences reported per file.</summary>
    private const int MaxDifferences = 20;

    private const string Todo = "TODO";

    private static readonly Lazy<Dictionary<string, List<ExpectedLine>>> Expected = new(ReadExpected);

    static RealWorldTests()
    {
#if NET
        // Files in other encodings than UTF-8 (e.g. windows-1252) need the code page encodings on .NET.
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
#endif
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Sets => new(TestSet.All.Select(s => s.Id));

    [Fact]
    public void The_expectations_list_every_set_once_and_explain_every_line()
    {
        var sets = TestSet.All.Select(s => s.Id).ToList();
        var listed = Expected.Value.Keys.ToList();

        Assert.Empty(sets.Except(listed, StringComparer.Ordinal));
        Assert.Empty(listed.Except(sets, StringComparer.Ordinal));
        Assert.Empty(Expected.Value.SelectMany(e => e.Value.Where(l => l.Reason == Todo).Select(l => $"[{e.Key}] {l.Outcome}")));
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public async Task A_public_task_data_set_gives_what_was_reviewed(string id)
    {
        await TestFiles.RequireAsync();
        var set = TestSet.All.Single(s => s.Id == id);
        set.CheckCache();

        var actual = await ExamineAsync(set);
        var expected = Expected.Value.TryGetValue(id, out var lines) ? lines : [];

        if (Environment.GetEnvironmentVariable("AGRISHARP_WRITE_ACTUAL") is { Length: > 0 } folder)
        {
            var reasons = expected.ToDictionary(l => l.Outcome, l => l.Reason, StringComparer.Ordinal);
            var block = new[] { $"[{id}]" }
                .Concat(actual.Select(a => $"{a}  # {(reasons.TryGetValue(a, out var reason) ? reason : Todo)}"))
                .Append(string.Empty);
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, id.Replace('/', '~') + ".txt"), block);
        }

        var missing = expected.Select(l => l.Outcome).Except(actual, StringComparer.Ordinal).ToList();
        var unexpected = actual.Except(expected.Select(l => l.Outcome), StringComparer.Ordinal).ToList();
        Assert.True(
            missing.Count == 0 && unexpected.Count == 0,
            $"[{id}] no longer gives what was reviewed (set AGRISHARP_WRITE_ACTUAL to write a candidate block)."
                + string.Concat(missing.Select(m => $"{Environment.NewLine}  no longer: {m}"))
                + string.Concat(unexpected.Select(u => $"{Environment.NewLine}  now:       {u}")));
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public async Task Validating_a_public_set_reports_what_saving_it_reports_and_changes_nothing(string id)
    {
        await TestFiles.RequireAsync();
        var set = TestSet.All.Single(s => s.Id == id);
        LoadResult validated;
        try
        {
            validated = await TaskDataSet.LoadAsync(set.LoadPath, cancellationToken: Ct);
        }
        catch (Exception e) when (e is IsoXmlException or IOException or InvalidDataException)
        {
            return;
        }

        var plain = await TaskDataSet.LoadAsync(set.LoadPath, cancellationToken: Ct);
        var validation = (await validated.TaskDataSet.ValidateAsync(cancellationToken: Ct));
        var normalizedValidation = (await validated.TaskDataSet.ValidateAsync(new ValidationOptions { Normalize = true }, Ct));
        var afterValidation = new MemoryTaskDataStore();
        var saved = await validated.TaskDataSet.SaveAsync(afterValidation, cancellationToken: Ct);
        var withoutValidation = new MemoryTaskDataStore();
        _ = await plain.TaskDataSet.SaveAsync(withoutValidation, cancellationToken: Ct);
        var normalized = await plain.TaskDataSet.SaveAsync(new MemoryTaskDataStore(), new SaveOptions { Normalize = true }, Ct);

        // Structure and references: exactly what the save reports. Duplicated zone codes come from the grid rule, an
        // unknown point file layout from reading the point files.
        // Validation names the files as loading found them, e.g. in a folder of a zip or as a single XML file of another
        // name; the save names those it wrote, next to TASKDATA.XML.
        static string[] Checks(IEnumerable<Diagnostic> diagnostics) => diagnostics
            .Where(d => d.Code.StartsWith("ISOX1", StringComparison.Ordinal) || d.Code.StartsWith("ISOX2", StringComparison.Ordinal))
            .Where(d => d.Descriptor != IsoXmlDiagnostics.DuplicateTreatmentZoneCode
                && d.Descriptor != IsoXmlDiagnostics.PointFileLayoutUnknown)
            .Select(d => $"{d.Code} {AsSaved(d.Location)} {d.Message}")
            .OrderBy(t => t, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(Checks(saved.Diagnostics), Checks(validation.Diagnostics));
        Assert.Equal(Checks(normalized.Diagnostics), Checks(normalizedValidation.Diagnostics));

        // The set's files: the problems with them that loading reported, and no other kinds, besides those in TimeLog
        // headers and point files, which loading does not read, and files no element names, which only validation
        // reports.
        var loaded = plain.Diagnostics.Select(d => d.Code).ToHashSet(StringComparer.Ordinal);
        var validatedCodes = validation.Diagnostics.Select(d => d.Code).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(
            validation.Diagnostics, d => d.Code.StartsWith("ISOX5", StringComparison.Ordinal) && !loaded.Contains(d.Code) && !ValidationOnlyFileCodes.Contains(d.Code));
        string[] fileState = ["ISOX5004", "ISOX5013", "ISOX5014", "ISOX5015", "ISOX5016", "ISOX5030"];
        Assert.All(fileState.Where(loaded.Contains), code => Assert.Contains(code, validatedCodes));

        // Grids: the rule reports as many grids as cannot be read as they are, when each grid has what the reader needs
        // besides a usable zone and the right size (type, rows, columns, an available file, a unique zone code).
        await AssertGridsMatchTheReaderAsync(validated.TaskDataSet, validation);

        // TimeLog headers: what opening each TimeLog finds in its header, or that it cannot be opened for its header.
        await AssertTimeLogHeadersMatchTheReaderAsync(validated.TaskDataSet, validation);

        // Nothing changed: the save after validating writes the same files.
        Assert.Equal(withoutValidation.Paths.OrderBy(p => p, StringComparer.Ordinal), afterValidation.Paths.OrderBy(p => p, StringComparer.Ordinal));
        Assert.All(withoutValidation.Paths, p => Assert.Equal(withoutValidation.GetFile(p), afterValidation.GetFile(p)));
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public async Task Converting_a_public_set_gives_a_set_that_fits_the_target_version_or_changes_nothing(string id)
    {
        await TestFiles.RequireAsync();
        var set = TestSet.All.Single(s => s.Id == id);
        LoadResult loaded;
        try
        {
            loaded = await TaskDataSet.LoadAsync(set.LoadPath, cancellationToken: Ct);
        }
        catch (Exception e) when (e is IsoXmlException or IOException or InvalidDataException)
        {
            return;
        }

        var converted = loaded.TaskDataSet;
        var target = converted.TaskData.VersionMajor == IsoVersion.V4 ? IsoVersion.V3 : IsoVersion.V4;
        var before = new MemoryTaskDataStore();
        _ = await converted.SaveAsync(before, cancellationToken: Ct);

        var result = await converted.ConvertAsync(target, cancellationToken: Ct);

        var after = new MemoryTaskDataStore();
        var saved = await converted.SaveAsync(after, cancellationToken: Ct);
        if (result.HasErrors)
        {
            // Refused: nothing changed.
            Assert.Equal(before.Paths.OrderBy(p => p, StringComparer.Ordinal), after.Paths.OrderBy(p => p, StringComparer.Ordinal));
            Assert.All(before.Paths, p => Assert.Equal(before.GetFile(p), after.GetFile(p)));
            return;
        }

        // Converted: nothing remains that the target version lacks.
        string[] versionCodes = ["ISOX1006", "ISOX1009", "ISOX1013"];
        Assert.Equal(target, converted.TaskData.VersionMajor);
        Assert.DoesNotContain(saved.Diagnostics, d => versionCodes.Contains(d.Code));
        Assert.DoesNotContain((await converted.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => versionCodes.Contains(d.Code));
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public async Task The_regions_of_a_public_set_measure_the_same_whichever_way_and_where_their_rings_start(string id)
    {
        await TestFiles.RequireAsync();
        var set = TestSet.All.Single(s => s.Id == id);
        TaskDataSet loaded;
        try
        {
            loaded = (await TaskDataSet.LoadAsync(set.LoadPath, cancellationToken: Ct)).TaskDataSet;
        }
        catch (Exception e) when (e is IsoXmlException or IOException or InvalidDataException)
        {
            return;
        }

        foreach (var partfield in loaded.TaskData.Partfields)
        {
            GeoRegion region;
            try
            {
                region = await loaded.ReadRegionAsync(partfield, Ct);
            }
            catch (Exception e) when (e is IsoXmlException or IOException)
            {
                continue;
            }

            var rings = region.Exteriors.Concat(region.Interiors).ToList();
            Assert.Equal(
                rings.Count(r => r.Select(p => (p.Latitude, p.Longitude)).Distinct().Count() < 3),
                region.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.RingTooFewPositions));
            foreach (var ring in rings)
            {
                var area = GeoMeasure.Area(ring);
                Assert.True(area >= 0 && !double.IsInfinity(area));
                var rotated = ring.Skip(ring.Count / 2).Concat(ring.Take(ring.Count / 2)).ToList();
                Assert.Equal(area, GeoMeasure.Area(rotated), Math.Max(1e-6, area * 1e-9));
                Assert.Equal(area, GeoMeasure.Area([.. ring.Reverse()]), Math.Max(1e-6, area * 1e-9));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public async Task Validating_a_public_set_reports_the_partfield_areas_its_regions_contradict(string id)
    {
        await TestFiles.RequireAsync();
        var set = TestSet.All.Single(s => s.Id == id);
        TaskDataSet loaded;
        try
        {
            loaded = (await TaskDataSet.LoadAsync(set.LoadPath, cancellationToken: Ct)).TaskDataSet;
        }
        catch (Exception e) when (e is IsoXmlException or IOException or InvalidDataException)
        {
            return;
        }

        // What the regions say, partfield by partfield, for those whose rings can all be read completely.
        var differs = new List<Model.IsoPartfield>();
        var notStated = new List<Model.IsoPartfield>();
        foreach (var partfield in loaded.TaskData.Partfields.Where(p => p.HasArea))
        {
            GeoRegion region;
            try
            {
                region = await loaded.ReadRegionAsync(partfield, Ct);
            }
            catch (Exception e) when (e is IsoXmlException or IOException)
            {
                continue;
            }

            if (region.Diagnostics.Any(d => d.Descriptor != IsoXmlDiagnostics.RingTooFewPositions))
            {
                continue;
            }

            var area = GeoMeasure.Area(region);
            if (area < 0.5)
            {
                continue;
            }

            if (partfield.Area == 0)
            {
                notStated.Add(partfield);
            }
            else if (Math.Abs(partfield.Area - area) > area * 0.01)
            {
                differs.Add(partfield);
            }
        }

        // Validation reports exactly those, by the partfields' IDs.
        var validation = await loaded.ValidateAsync(cancellationToken: Ct);
        string[] Reported(DiagnosticDescriptor descriptor) => [.. validation.Diagnostics
            .Where(d => d.Descriptor == descriptor && d.Message.StartsWith("IsoPartfield.", StringComparison.Ordinal))
            .Select(d => d.Location.ElementId?.ToString() ?? "-")
            .OrderBy(i => i, StringComparer.Ordinal)];
        static string[] Ids(IEnumerable<Model.IsoPartfield> partfields) =>
            [.. partfields.Select(p => p.Id?.ToString() ?? "-").OrderBy(i => i, StringComparer.Ordinal)];
        Assert.Equal(Ids(differs), Reported(IsoXmlDiagnostics.StatedAreaDiffers));
        Assert.Equal(Ids(notStated), Reported(IsoXmlDiagnostics.StatedAreaZero));
    }

    private static readonly string[] TimeLogHeaderCodes = ["ISOX5019", "ISOX5020", "ISOX5032"];

    private static readonly string[] ValidationOnlyFileCodes =
        [.. TimeLogHeaderCodes, "ISOX5028", "ISOX5029", "ISOX5031", "ISOX5033"];

    private static async Task AssertTimeLogHeadersMatchTheReaderAsync(TaskDataSet set, ValidationResult validation)
    {
        var expected = new List<string>();
        var opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var timeLog in set.TaskData.Tasks.SelectMany(t => t.TimeLogs).Where(t => t.FileName.Length > 0 && t.Type == Model.IsoTimeLogType.Binary))
        {
            // The header must be there; opening reads it after it finds the binary file.
            if (set.Files.Find(timeLog.FileName + ".XML") is not { IsAvailable: true } header
                || set.Files.Find(timeLog.FileName + ".BIN") is not { IsAvailable: true }
                || !opened.Add(header.Name))
            {
                continue;
            }

            try
            {
                await using var reader = await set.OpenTimeLogAsync(timeLog, Ct);
                expected.AddRange(reader.Diagnostics.Select(d => $"{d.Code} {d.Message}"));
            }
            catch (IsoXmlFormatException e)
            {
                expected.Add($"ISOX5032 {e.Location?.FilePath}");
            }
        }

        // Validation also reads a header whose binary file is missing; opening stops at the binary file first.
        var reported = validation.Diagnostics
            .Where(d => TimeLogHeaderCodes.Contains(d.Code))
            .Where(d => opened.Any(name => d.Location.FilePath is { } path && (path == name || path.EndsWith("/" + name, StringComparison.Ordinal))))
            .Select(d => d.Descriptor == IsoXmlDiagnostics.TimeLogHeaderNotRead ? $"ISOX5032 {d.Location.FilePath}" : $"{d.Code} {d.Message}");
        Assert.Equal(expected.OrderBy(t => t, StringComparer.Ordinal), reported.OrderBy(t => t, StringComparer.Ordinal));
    }

    private static async Task AssertGridsMatchTheReaderAsync(TaskDataSet set, ValidationResult validation)
    {
        var grids = set.TaskData.Tasks.SelectMany(t => t.Grids.Select(g => (Task: t, Grid: g))).ToList();
        static bool Comparable(TaskDataSet set, Model.IsoTask task, Model.IsoGrid grid) =>
            grid.HasType && grid.Type is Model.IsoGridType.Type1 or Model.IsoGridType.Type2
            && grid.HasMaximumRow && grid.HasMaximumColumn && grid.FileName.Length > 0
            && set.Files.Find(grid.FileName + ".BIN") is { IsAvailable: true, Length: not null }
            && (grid.TreatmentZoneCode is not { } code || task.TreatmentZones.Count(z => z.HasCode && z.Code == code) <= 1);
        if (grids.Count == 0 || !grids.All(g => Comparable(set, g.Task, g.Grid)))
        {
            return;
        }

        var unreadable = 0;
        foreach (var (_, grid) in grids)
        {
            try
            {
                var cells = await set.ReadGridCellsAsync(grid, Ct);
                unreadable += cells.Diagnostics.Any(d => d.Descriptor == IsoXmlDiagnostics.GridFileTooLong) ? 1 : 0;
            }
            catch (IsoXmlLimitExceededException)
            {
                return;
            }
            catch (IsoXmlFormatException)
            {
                unreadable++;
            }
        }

        Assert.Equal(
            unreadable,
            validation.Diagnostics.Count(d => d.Descriptor == IsoXmlDiagnostics.GridFileSizeMismatch || d.Descriptor == IsoXmlDiagnostics.GridZoneUnusable));
    }

    /// <summary>What a set gives: one line per kind of outcome and area, with a count; sorted.</summary>
    private static async Task<List<string>> ExamineAsync(TestSet set)
    {
        var outcomes = new List<string>();
        LoadResult load;
        try
        {
            load = await TaskDataSet.LoadAsync(set.LoadPath, cancellationToken: Ct);
        }
        catch (Exception e) when (e is IsoXmlException or IOException or InvalidDataException)
        {
            return [$"load refused {e.GetType().Name}"];
        }

        var read = new List<string>();
        Add(read, "load", load.Diagnostics);
        await ReadEverythingAsync(load.TaskDataSet, read);
        outcomes.AddRange(read);

        var first = new MemoryTaskDataStore();
        Add(outcomes, "save", (await load.TaskDataSet.SaveAsync(first, cancellationToken: Ct)).Diagnostics);
        outcomes.AddRange(CompareWithOriginal(set, first));

        // The library's own output read back: anything it reports beyond what the original gave is new.
        var reloaded = await TaskDataSet.LoadAsync(first, cancellationToken: Ct);
        var reread = new List<string>();
        Add(reread, "load", reloaded.Diagnostics);
        await ReadEverythingAsync(reloaded.TaskDataSet, reread);
        foreach (var line in read)
        {
            reread.Remove(line);
        }

        outcomes.AddRange(reread.Select(r => $"reload new {r}"));

        var second = new MemoryTaskDataStore();
        _ = await reloaded.TaskDataSet.SaveAsync(second, cancellationToken: Ct);
        foreach (var path in first.Paths.Union(second.Paths).Where(p => !first.Paths.Contains(p) || !second.Paths.Contains(p) || !first.GetFile(p).SequenceEqual(second.GetFile(p))))
        {
            outcomes.Add($"roundtrip not stable {FileName(path)}");
        }

        return outcomes.GroupBy(o => o, StringComparer.Ordinal)
            .Select(g => g.Count() == 1 ? g.Key : $"{g.Key} x{g.Count()}")
            .OrderBy(o => o, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Reads every TimeLog, grid and point file the model reaches today: points of treatment zones and partfields (extend
    /// this when more elements with points are typed).
    /// </summary>
    private static async Task ReadEverythingAsync(TaskDataSet set, List<string> outcomes)
    {
        foreach (var task in set.TaskData.Tasks)
        {
            foreach (var timeLog in task.TimeLogs)
            {
                await TryAsync(outcomes, "timelog", async () =>
                {
                    await using var reader = await set.OpenTimeLogAsync(timeLog, Ct);
                    await foreach (var _ in reader.WithCancellation(Ct))
                    {
                    }

                    Add(outcomes, "timelog", reader.Diagnostics);
                });
            }

            foreach (var grid in task.Grids)
            {
                await TryAsync(outcomes, "grid", async () => Add(outcomes, "grid", (await set.ReadGridCellsAsync(grid, Ct)).Diagnostics));
            }

            foreach (var points in task.TreatmentZones.SelectMany(z => z.Polygons).SelectMany(p => p.LineStrings).Select(l => l.Points))
            {
                await TryAsync(outcomes, "points", async () => Add(outcomes, "points", (await set.ReadPointsAsync(points, Ct)).Diagnostics));
            }
        }

        foreach (var partfield in set.TaskData.Partfields)
        {
            var lists = partfield.Polygons.SelectMany(p => p.LineStrings).Concat(partfield.LineStrings).Select(l => l.Points).Append(partfield.Points);
            foreach (var points in lists)
            {
                await TryAsync(outcomes, "points", async () => Add(outcomes, "points", (await set.ReadPointsAsync(points, Ct)).Diagnostics));
            }
        }
    }

    private static async Task TryAsync(List<string> outcomes, string area, Func<Task> read)
    {
        try
        {
            await read();
        }
        catch (Exception e) when (e is IsoXmlException or IOException or InvalidDataException)
        {
            outcomes.Add($"{area} refused {e.GetType().Name}");
        }
    }

    private static void Add(List<string> outcomes, string area, IEnumerable<Diagnostic> diagnostics) =>
        outcomes.AddRange(diagnostics.Select(d => $"{area} {d.Code} {d.Descriptor.Title}"));

    /// <summary>
    /// Differences between the files of the set and the first save. XML is compared node by node: element names,
    /// attributes and their values, order of children, text, comments and processing instructions; the declaration
    /// (encoding), namespace declarations and whitespace between elements are not compared. Other files, and XML that is
    /// not well-formed, are compared byte for byte. Only where values differ is shown, never the values.
    /// </summary>
    private static IEnumerable<string> CompareWithOriginal(TestSet set, MemoryTaskDataStore saved)
    {
        var originals = set.OriginalFiles();
        var savedByName = saved.Paths.ToDictionary(FileName, p => saved.GetFile(p), StringComparer.OrdinalIgnoreCase);
        foreach (var (name, content) in originals)
        {
            var savedName = set.Kind == TestSetKind.Xml ? "TASKDATA.XML" : name;
            if (!savedByName.TryGetValue(savedName, out var copy))
            {
                yield return $"roundtrip dropped {name}";
            }
            else if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && IsWellFormed(content))
            {
                var original = Parse(content);
                var differences = new List<string>();
                NodeDifferences(original.Root!, Parse(copy).Root!, "/" + original.Root!.Name.LocalName, differences);
                foreach (var difference in differences.Take(MaxDifferences))
                {
                    yield return $"roundtrip changed {name}: {difference}";
                }

                if (differences.Count > MaxDifferences)
                {
                    yield return $"roundtrip changed {name}: more differences";
                }
            }
            else if (!content.SequenceEqual(copy))
            {
                yield return $"roundtrip changed {name}: bytes";
            }
        }

        var originalNames = new HashSet<string>(originals.Select(o => set.Kind == TestSetKind.Xml ? "TASKDATA.XML" : o.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var name in savedByName.Keys.Where(n => !originalNames.Contains(n)))
        {
            yield return $"roundtrip added {name}";
        }
    }

    private static bool IsWellFormed(byte[] content)
    {
        try
        {
            _ = Parse(content);
            return true;
        }
        catch (System.Xml.XmlException)
        {
            return false;
        }
    }

    private static XDocument Parse(byte[] content) => XDocument.Load(new MemoryStream(content));

    private static void NodeDifferences(XElement a, XElement b, string path, List<string> differences)
    {
        if (a.Name != b.Name)
        {
            differences.Add($"{path} element name");
            return;
        }

        var attributesA = a.Attributes().Where(x => !x.IsNamespaceDeclaration).ToDictionary(x => x.Name.ToString(), x => x.Value);
        var attributesB = b.Attributes().Where(x => !x.IsNamespaceDeclaration).ToDictionary(x => x.Name.ToString(), x => x.Value);
        foreach (var name in attributesA.Keys.Union(attributesB.Keys).OrderBy(n => n, StringComparer.Ordinal))
        {
            var inA = attributesA.TryGetValue(name, out var valueA);
            var inB = attributesB.TryGetValue(name, out var valueB);
            if (inA != inB)
            {
                differences.Add($"{path}/@{name} {(inA ? "removed" : "added")}");
            }
            else if (valueA != valueB)
            {
                differences.Add($"{path}/@{name} value");
            }
        }

        if (!Others(a).SequenceEqual(Others(b), StringComparer.Ordinal))
        {
            differences.Add($"{path} text, comments or processing instructions");
        }

        var childrenA = a.Elements().ToList();
        var childrenB = b.Elements().ToList();
        for (var i = 0; i < Math.Min(childrenA.Count, childrenB.Count); i++)
        {
            var name = childrenA[i].Name.LocalName;
            var index = childrenA.Take(i + 1).Count(c => c.Name.LocalName == name);
            NodeDifferences(childrenA[i], childrenB[i], $"{path}/{name}[{index}]", differences);
        }

        if (childrenA.Count != childrenB.Count)
        {
            differences.Add($"{path} children {(childrenA.Count > childrenB.Count ? "removed" : "added")}");
        }
    }

    /// <summary>The nodes of an element other than child elements, ignoring whitespace-only text.</summary>
    private static IEnumerable<string> Others(XElement element) => element.Nodes().Select(n => n switch
    {
        XText text => string.IsNullOrWhiteSpace(text.Value) ? null : "text:" + text.Value.Trim(),
        XComment comment => "comment:" + comment.Value,
        XProcessingInstruction instruction => $"pi:{instruction.Target} {instruction.Data}",
        _ => null,
    }).Where(n => n is not null)!;

    private static string FileName(string path) => path.Substring(path.LastIndexOf('/') + 1);

    /// <summary>Reads <c>expected.txt</c>: <c>[set id]</c> headers, each followed by its lines <c>outcome  # reason</c>.</summary>
    private static Dictionary<string, List<ExpectedLine>> ReadExpected()
    {
        var result = new Dictionary<string, List<ExpectedLine>>(StringComparer.Ordinal);
        List<ExpectedLine>? current = null;
        var number = 0;
        foreach (var raw in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "RealWorld", "expected.txt")))
        {
            number++;
            var parts = raw.Split(['#'], 2);
            var line = parts[0].Trim();
            var reason = parts.Length < 2 ? string.Empty : parts[1].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '[')
            {
                var id = line.Substring(1, line.Length - 2);
                if (line[line.Length - 1] != ']' || result.ContainsKey(id))
                {
                    throw new InvalidDataException($"expected.txt, line {number}: a malformed or repeated set header.");
                }

                result.Add(id, current = []);
            }
            else if (current is null || reason.Length == 0)
            {
                throw new InvalidDataException($"expected.txt, line {number}: an outcome needs a set header before it and a reason after #.");
            }
            else
            {
                current.Add(new ExpectedLine(line, reason));
            }
        }

        return result;
    }

    private sealed record ExpectedLine(string Outcome, string Reason);

    // A location with the name its file has after saving: external and link list files keep theirs, without the
    // folder; the root file, TASKDATA.XML or a single XML file of another name, is TASKDATA.XML. Other files keep
    // their path.
    private static DiagnosticLocation AsSaved(DiagnosticLocation location)
    {
        if (location.FilePath is not { } path)
        {
            return location;
        }

        var name = path.Substring(path.LastIndexOf('/') + 1);
        var external = System.Text.RegularExpressions.Regex.IsMatch(
            name, @"^([A-Z]{3}[0-9]{5}|LINKLIST)\.XML$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var root = !external && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
        return location with { FilePath = external ? name : root ? "TASKDATA.XML" : path };
    }
}

/// <summary>How a test set is loaded.</summary>
internal enum TestSetKind
{
    Folder,
    Zip,
    Xml,
}

/// <summary>A task data set among the test files: a folder with TASKDATA.XML, a zip file, or a single XML file.</summary>
internal sealed record TestSet(string Id, TestSetKind Kind, string LoadPath, IReadOnlyList<TestFile> Files)
{
    /// <summary>The sets of all sources (the <c>.xsd</c> schema files are no set), ordered by ID.</summary>
    public static IReadOnlyList<TestSet> All { get; } = Find();

    /// <summary>Fails when the cached folder of a folder set holds files the manifest does not list, as the set would load them.</summary>
    public void CheckCache()
    {
        if (Kind != TestSetKind.Folder)
        {
            return;
        }

        var listed = new HashSet<string>(Files.Select(f => Path.GetFullPath(TestFiles.LocalPath(f))), StringComparer.OrdinalIgnoreCase);
        var extra = Directory.GetFiles(LoadPath).Where(f => !listed.Contains(Path.GetFullPath(f))).ToList();
        Assert.True(extra.Count == 0, $"The cache folder {LoadPath} holds files the manifest does not list; delete them: {string.Join(", ", extra.Select(Path.GetFileName))}");
    }

    /// <summary>The files of the set as they were downloaded: name and content (zip entries for a zip file).</summary>
    public List<(string Name, byte[] Content)> OriginalFiles()
    {
        if (Kind != TestSetKind.Zip)
        {
            return Files.Select(f => (f.Path.Substring(f.Path.LastIndexOf('/') + 1), File.ReadAllBytes(TestFiles.LocalPath(f)))).ToList();
        }

        // The set is the folder of the zip's top-most TASKDATA.XML.
        using var zip = ZipFile.OpenRead(LoadPath);
        var root = zip.Entries.Where(e => e.Name.Equals("TASKDATA.XML", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.FullName.Substring(0, e.FullName.Length - e.Name.Length))
            .OrderBy(f => f.Count(c => c == '/')).FirstOrDefault() ?? string.Empty;
        return zip.Entries.Where(e => e.Name.Length > 0 && e.FullName == root + e.Name).Select(e =>
        {
            using var stream = e.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return (e.Name, copy.ToArray());
        }).ToList();
    }

    private static List<TestSet> Find()
    {
        var sets = new List<TestSet>();
        foreach (var bySource in TestFiles.Files.Where(f => !f.Path.EndsWith(".xsd", StringComparison.OrdinalIgnoreCase)).GroupBy(f => f.Source))
        {
            var byFolder = bySource.GroupBy(f => f.Path.Substring(0, Math.Max(0, f.Path.LastIndexOf('/'))));
            foreach (var folder in byFolder)
            {
                var isSet = folder.Any(f => Name(f).Equals("TASKDATA.XML", StringComparison.OrdinalIgnoreCase));
                if (isSet)
                {
                    var files = folder.ToList();
                    var path = Path.GetDirectoryName(TestFiles.LocalPath(files[0]))!;
                    sets.Add(new TestSet($"{bySource.Key.Name}/{folder.Key}", TestSetKind.Folder, path, files));
                }

                foreach (var file in folder)
                {
                    if (Name(file).EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        sets.Add(new TestSet($"{bySource.Key.Name}/{file.Path}", TestSetKind.Zip, TestFiles.LocalPath(file), [file]));
                    }
                    else if (!isSet && Name(file).EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    {
                        sets.Add(new TestSet($"{bySource.Key.Name}/{file.Path}", TestSetKind.Xml, TestFiles.LocalPath(file), [file]));
                    }
                }
            }
        }

        return sets.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
    }

    private static string Name(TestFile file) => file.Path.Substring(file.Path.LastIndexOf('/') + 1);
}
