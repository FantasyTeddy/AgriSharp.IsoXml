using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// <see cref="Diagnostic.Arguments"/>: the values a message is formatted from, with outcomes and reasons as enum values,
/// so that a consumer can word a diagnostic its own way.
/// </summary>
public sealed class DiagnosticArgumentsTests
{
    private const string Root4 =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_reason_is_an_enum_value_and_the_values_it_names_follow_it()
    {
        var set = await LoadAsync(Root4 + """<TSK A="TSK1" G="1"><GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" I="2" J="9"/></TSK></ISO11783_TaskData>""");

        var diagnostic = Assert.Single(
            (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.GridZoneUnusable);

        Assert.Equal(["GRD of TSK TSK1", 2, GridZoneProblem.ZoneMissing, (byte)9], diagnostic.Arguments);
        Assert.Equal("GRD of TSK TSK1 is of type 2, but its task has no treatment zone 9, so its cells hold no values", diagnostic.Message);
    }

    [Fact]
    public async Task A_consumer_can_word_a_diagnostic_from_its_code_and_arguments()
    {
        var set = await LoadAsync(Root4 + """<TSK A="TSK1" G="1"><GRD A="47" B="8" C="0.0001" D="0.0002" E="3" F="2" G="GRD00001" I="2"/></TSK></ISO11783_TaskData>""");
        var diagnostic = Assert.Single(
            (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.GridZoneUnusable);

        // A German text of the consumer's own, with words of its own for the reason.
        string Reason(GridZoneProblem problem) => problem switch
        {
            GridZoneProblem.NoZoneCode => "es nennt keine Behandlungszone",
            _ => problem.ToString(),
        };
        var arguments = diagnostic.Arguments.Select(a => a is GridZoneProblem p ? Reason(p) : a).ToArray();
        var german = string.Format(CultureInfo.InvariantCulture, "{0} hat den Typ {1}, aber {2}", arguments);

        Assert.Equal("ISOX3002", diagnostic.Code);
        Assert.Equal("GRD of TSK TSK1 hat den Typ 2, aber es nennt keine Behandlungszone", german);
    }

    [Fact]
    public async Task A_conversion_refusal_carries_its_reason_and_the_values_it_names()
    {
        var set = await LoadAsync(Root4 + """<TSK A="TSK1" G="1"><WAN A="WKR1"><ASP A="2026-05-04T08:00:00" D="4"><PTN A="47.5" B="8.5"/><PTN A="47.6" B="8.6"/></ASP></WAN></TSK><WKR A="WKR1" B="Miller"/></ISO11783_TaskData>""");

        var result = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);

        var refused = Assert.Single(result.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.CannotBeConverted);
        Assert.Equal(["ASP", 3, ConversionRefusal.ChildCountOutOfRange, 2, "PTN", 0, 1], refused.Arguments);
        Assert.Equal("ASP cannot be converted to ISOXML version 3: it has 2 PTN elements; version 3 allows 0 to 1", refused.Message);
    }

    [Fact]
    public async Task What_happens_to_a_file_is_an_outcome()
    {
        var set = await LoadAsync(Root4 + """<XFR A="CTR00001" B="1"/></ISO11783_TaskData>""");

        var diagnostic = Assert.Single(
            (await set.ValidateAsync(cancellationToken: Ct)).Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.ExternalFileMissing);

        Assert.Equal(["CTR00001.XML", FileOutcome.Kept], diagnostic.Arguments);
        Assert.EndsWith("and the reference is kept", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_reason_and_outcome_has_its_words_in_the_message()
    {
        Enum[] values =
        [
            .. Values<FileOutcome>(),
            .. Values<GridZoneProblem>(),
            .. Values<ConversionRefusal>(),
            .. Values<TimeLogHeaderIssue>(),
            .. Values<ChildCountLimit>(),
            .. Values<MissingFileRemedy>(),
            .. Values<PointFileFields>().Where(f => !f.Equals(PointFileFields.None)),
        ];

        foreach (var value in values)
        {
            object?[] args = [value, "1", "2", "3", "4", "5", "6"];
            var words = Assert.IsType<string>(DiagnosticPhrases.InWords(args)[0]);
            Assert.False(words.Length == 0 || string.Equals(words, value.ToString(), StringComparison.Ordinal), $"{value.GetType().Name}.{value}: {words}");
        }
    }

    [Fact]
    public void A_diagnostic_keeps_a_copy_of_its_arguments()
    {
        object?[] args = ["GRD of TSK TSK1", 2, GridZoneProblem.NoZoneCode, null];

        var diagnostic = Diagnostic.Create(IsoXmlDiagnostics.GridZoneUnusable, DiagnosticLocation.None, args);
        args[1] = 99;

        Assert.Equal(["GRD of TSK TSK1", 2, GridZoneProblem.NoZoneCode, null], diagnostic.Arguments);
        Assert.Empty(new Diagnostic(IsoXmlDiagnostics.GridZoneUnusable, DiagnosticSeverity.Error, "Text", DiagnosticLocation.None).Arguments);
    }

    private static Enum[] Values<T>()
        where T : struct, Enum =>
        [.. typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (Enum)f.GetValue(null)!)];

    private static async Task<TaskDataSet> LoadAsync(string xml)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(xml));
        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }
}
