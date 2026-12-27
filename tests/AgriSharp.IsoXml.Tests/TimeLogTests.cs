using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Reading TimeLogs: the header and the binary records.</summary>
public sealed class TimeLogTests
{
    private const string TaskData =
        """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
        + """<TSK A="TSK1" G="1"><TLG A="TLG00001" C="1"/></TSK></ISO11783_TaskData>""";

    private const string Header =
        """<TIM A="" D="4"><PTN A="" B="" C="" D=""/><DLV A="0043" B="" C="DET1"/><DLV A="0074" B="" C="DET-2" D="61184" E="0" F="15"/></TIM>""";

    private static readonly DateTime Day = new(2026, 12, 5);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_header_describes_the_records()
    {
        var log = await OpenAsync(Header, []);

        Assert.Equal("TLG00001", log.Name);
        Assert.Empty(log.Diagnostics);
        Assert.Equal("LLLL-----", Shape(log.Header.Position));
        Assert.Equal(2, log.Header.ValueDefinitions.Count);
        var rate = log.Header.ValueDefinitions[1];
        Assert.Equal(1, rate.Index);
        Assert.Equal(new IsoDdi(0x0074), rate.Ddi);
        Assert.Equal(IsoId.Parse("DET-2"), rate.DeviceElementId);
        Assert.Equal(61184u, rate.Pgn);
        Assert.Equal((byte)15, rate.PgnStopBit);
        Assert.Equal("DLV 0: DDI 0043 (DET1)", log.Header.ValueDefinitions[0].ToString());
    }

    [Fact]
    public async Task Records_hold_their_time_position_and_values()
    {
        var log = await OpenAsync(Header, [
            .. Record(Day.AddHours(8), [(1, 5)], north: 475_000_000, east: 85_000_000, up: 432_100, status: 4),
            .. Record(Day.AddHours(8).AddSeconds(1), [(0, 7), (1, 6)], north: 475_000_010, east: 85_000_000, up: 432_000, status: 5),
        ]);

        var records = await ReadAsync(log);

        Assert.Equal(2, records.Count);
        var first = records[0];
        Assert.Equal(Day.AddHours(8), first.Time);
        Assert.Equal(DateTimeKind.Unspecified, first.Time.Kind);
        Assert.Equal(new GeoPosition(47.5, 8.5, 432_100), first.Position);
        Assert.Equal(IsoPositionStatus.RtkFixedInteger, first.PositionStatus);
        Assert.Null(first.Pdop);
        Assert.Equal(TimeLogIssue.None, first.Issue);
        Assert.Equal(0, first.ByteOffset);
        Assert.True(first.TryGetValue(log.Header.ValueDefinitions[1], out var rate));
        Assert.Equal(5, rate);
        Assert.False(first.TryGetValue(log.Header.ValueDefinitions[0], out _));
        Assert.Equal([7, 6], records[1].Values.Select(v => v.Value));
        Assert.Equal(6 + 13 + 1 + 5, records[1].ByteOffset);
    }

    [Fact]
    public async Task States_carry_the_last_known_values_forward()
    {
        await using var reader = await OpenAsync(Header, [
            .. Record(Day, [(0, 1), (1, 2)], 1, 2, 3, 4),
            .. Record(Day.AddSeconds(1), [(1, 3)], 1, 2, 3, 4),
        ]);

        var states = new List<TimeLogState>();
        await foreach (var state in reader.ReadStatesAsync(Ct))
        {
            states.Add(state);
        }

        Assert.True(states[1].TryGetValue(reader.Header.ValueDefinitions[0], out var first));
        Assert.Equal(1, first);
        Assert.True(states[1].TryGetValue(reader.Header.ValueDefinitions[1], out var second));
        Assert.Equal(3, second);
        Assert.True(states[0].TryGetValue(reader.Header.ValueDefinitions[1], out var earlier));
        Assert.Equal(2, earlier);
        Assert.Equal(Day.AddSeconds(1), states[1].Time);
    }

    [Fact]
    public async Task Fixed_position_values_apply_to_every_record()
    {
        var log = await OpenAsync("""<TIM A="" D="4"><PTN A="" B="" D="4" E="1.5" G="12" H="" I=""/></TIM>""", [
            .. Time(Day.AddHours(1)), .. Int32(10_000_000), .. Int32(20_000_000), .. Int32(3_600_000), .. UInt16(16_775), 0,
        ]);

        var record = Assert.Single(await ReadAsync(log));

        Assert.Equal("LL-FF-FLL", Shape(log.Header.Position));
        Assert.Equal(TimeLogField.Fixed(IsoPositionStatus.RtkFixedInteger), log.Header.Position.PositionStatus);
        Assert.Equal(1.5, log.Header.Position.Pdop.FixedValue);
        Assert.Equal(new GeoPosition(1, 2), record.Position);
        Assert.Equal(IsoPositionStatus.RtkFixedInteger, record.PositionStatus);
        Assert.Equal(1.5, record.Pdop);
        Assert.Equal((byte)12, record.Satellites);
        Assert.Equal(new DateTime(2025, 12, 5, 1, 0, 0, DateTimeKind.Utc), record.GpsUtcTime);
        Assert.Equal(DateTimeKind.Utc, record.GpsUtcTime!.Value.Kind);
    }

    [Fact]
    public async Task Logged_and_fixed_position_fields_combine()
    {
        var log = await OpenAsync("""<TIM A="" D="4"><PTN A="47.5" B="" C="500" D="" E="" F="" G=""/></TIM>""", [
            .. Time(Day), .. Int32(85_000_000), 10, .. UInt16(12), .. UInt16(9), 7, 0,
        ]);

        var record = Assert.Single(await ReadAsync(log));

        Assert.Equal(new GeoPosition(47.5, 8.5, 500), record.Position);
        Assert.Equal((IsoPositionStatus)10, record.PositionStatus);
        Assert.Equal(1.2, record.Pdop);
        Assert.Equal(0.9, record.Hdop);
        Assert.Equal((byte)7, record.Satellites);
        Assert.Null(record.GpsUtcTime);
    }

    [Fact]
    public async Task A_logged_gps_time_is_utc()
    {
        var log = await OpenAsync("""<TIM A="" D="4"><PTN H="" I=""/></TIM>""", [
            .. Time(Day), .. Int32(3_600_500), .. UInt16(16_775), 0,
        ]);

        var record = Assert.Single(await ReadAsync(log));

        Assert.Null(record.Position);
        Assert.Equal(new DateTime(2025, 12, 5, 1, 0, 0, 500, DateTimeKind.Utc), record.GpsUtcTime);
    }

    [Fact]
    public async Task The_first_record_is_taken_as_it_is()
    {
        // As in isoxml-go, there is no previous time to judge the first one by.
        await using var reader = await OpenAsync(Header, [0xFF, .. Record(Day, [], 1, 2, 3, 4)]);

        // The stray byte shifts every field by one, so the record runs past the end of the file.
        var record = Assert.Single(await ReadAsync(reader));

        Assert.Equal(0, record.ByteOffset);
        Assert.Equal(0, record.SkippedBytes);
        Assert.Equal(TimeLogIssue.Truncated, record.Issue);
        Assert.NotEqual(Day, record.Time);
    }

    [Fact]
    public async Task Damaged_bytes_are_skipped_up_to_the_next_plausible_record()
    {
        var log = await OpenAsync(Header, [
            .. Record(Day, [(0, 1)], 1, 2, 3, 4),
            0xFF, 0xFF, 0xFF,
            .. Record(Day.AddSeconds(1), [(0, 2)], 1, 2, 3, 4),
        ]);

        var records = await ReadAsync(log);

        Assert.Equal(2, records.Count);
        Assert.Equal(TimeLogIssue.SkippedBytes, records[1].Issue);
        Assert.Equal(3, records[1].SkippedBytes);
        Assert.Equal(2, records[1].Values.Single().Value);
    }

    [Fact]
    public async Task Damage_longer_than_the_read_buffer_is_skipped()
    {
        var log = await OpenAsync(Header, [
            .. Record(Day, [(0, 1)], 1, 2, 3, 4),
            .. Enumerable.Repeat((byte)0xFF, 200_000),
            .. Record(Day.AddSeconds(1), [(0, 2)], 1, 2, 3, 4),
        ]);

        var records = await ReadAsync(log);

        Assert.Equal(2, records.Count);
        Assert.Equal(200_000, records[1].SkippedBytes);
        Assert.Equal(2, records[1].Values.Single().Value);
        Assert.Equal(0, log.UnreadBytes);
    }

    [Fact]
    public async Task A_stream_that_returns_a_few_bytes_at_a_time_gives_the_same_records()
    {
        // Records of different lengths with damage and trailing bytes, so that records, damage and the end of the file
        // fall across the reads and the buffer's refills.
        var binary = new List<byte>();
        for (var i = 0; i < 20_000; i++)
        {
            binary.AddRange(Record(Day.AddMilliseconds(i * 100L), [.. Enumerable.Range(0, i % 3).Select(v => ((byte)(v % 2), i + v))], i, -i, 3, 4));
            if (i % 5_000 == 4_999)
            {
                binary.AddRange(Enumerable.Repeat((byte)0xFF, 70_001));
            }
        }

        binary.AddRange([0xFF, 0xFF, 0xFF]);

        var whole = await OpenAsync(Header, [.. binary]);
        var expected = (await ReadAsync(whole)).Select(Describe).ToList();

        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        store.SetFile("TLG00001.XML", Encoding.UTF8.GetBytes(Header));
        store.SetFile("TLG00001.BIN", [.. binary]);
        var set = (await TaskDataSet.LoadAsync(new TrickleSource(store), cancellationToken: Ct)).TaskDataSet;
        await using var trickled = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        var actual = (await ReadAsync(trickled)).Select(Describe).ToList();

        Assert.Equal(20_000, expected.Count);
        Assert.Equal(expected, actual);
        // The last damaged stretch follows the last record, so it is unread, with the 3 bytes after it.
        Assert.Equal(70_004, whole.UnreadBytes);
        Assert.Equal(70_004, trickled.UnreadBytes);
        Assert.Equal(whole.Diagnostics.Select(d => d.Message), trickled.Diagnostics.Select(d => d.Message));

        static string Describe(TimeLogRecord r) =>
            $"{r.ByteOffset} {r.Time:O} {r.Position} {r.Issue} {r.SkippedBytes} {string.Join(",", r.Values.Select(v => v.ToString()))}";
    }

    [Fact]
    public async Task A_value_index_the_header_lacks_ends_the_record_and_reading_resumes()
    {
        var log = await OpenAsync(Header, [
            .. Record(Day, [(0, 1), (9, 2), (1, 3)], 1, 2, 3, 4),
            .. Record(Day.AddSeconds(1), [(1, 4)], 1, 2, 3, 4),
        ]);

        var records = await ReadAsync(log);

        Assert.Equal(TimeLogIssue.InvalidValueIndex, records[0].Issue);
        Assert.Equal([1], records[0].Values.Select(v => v.Value));
        Assert.Equal(TimeLogIssue.SkippedBytes, records[1].Issue);
        Assert.Equal(5, records[1].SkippedBytes);
        Assert.Equal(4, records[1].Values.Single().Value);
    }

    [Fact]
    public async Task Same_and_earlier_times_are_reported()
    {
        var log = await OpenAsync(Header, [
            .. Record(Day.AddHours(2), [], 1, 2, 3, 4),
            .. Record(Day.AddHours(2), [], 1, 2, 3, 4),
            .. Record(Day.AddHours(1.5), [], 1, 2, 3, 4),
            .. Record(Day.AddDays(1), [], 1, 2, 3, 4),
        ]);

        var records = await ReadAsync(log);

        Assert.Equal([TimeLogIssue.None, TimeLogIssue.SameTime, TimeLogIssue.EarlierTime, TimeLogIssue.None], records.Select(r => r.Issue));
    }

    [Fact]
    public async Task A_truncated_record_is_the_last_one()
    {
        var full = Record(Day, [(0, 1), (1, 2)], 1, 2, 3, 4);
        await using var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4), .. full.Take(full.Length - 2)]);


        var records = await ReadAsync(reader);

        Assert.Equal(TimeLogIssue.SameTime | TimeLogIssue.Truncated, records[1].Issue);
        Assert.Equal([1], records[1].Values.Select(v => v.Value));
        Assert.Equal(["ISOX5022", "ISOX5024"], reader.Diagnostics.Select(d => d.Code));
        Assert.Equal("The TimeLog 'TLG00001.BIN' ends inside the record at byte 20; the record holds what could be read", reader.Diagnostics[1].Message);
    }

    [Fact]
    public async Task A_record_reports_all_its_issues()
    {
        var log = await OpenAsync(Header, [
            .. Record(Day, [], 1, 2, 3, 4),
            0xFF,
            .. Record(Day, [(9, 1)], 1, 2, 3, 4),
        ]);

        var record = (await ReadAsync(log))[1];

        Assert.Equal(TimeLogIssue.SkippedBytes | TimeLogIssue.SameTime | TimeLogIssue.InvalidValueIndex, record.Issue);
        Assert.Equal(1, record.SkippedBytes);
    }

    [Fact]
    public async Task The_reader_sums_up_the_issues_of_the_file()
    {
        await using var reader = await OpenAsync(Header, [
            .. Record(Day.AddHours(1), [], 1, 2, 3, 4),
            0xFF, 0xFF,
            .. Record(Day.AddHours(1), [], 1, 2, 3, 4),
            .. Record(Day.AddHours(0.5), [(9, 1)], 1, 2, 3, 4),
            0xFF,
            .. Record(Day.AddHours(1), [], 1, 2, 3, 4),
            .. Record(Day.AddHours(1), [], 1, 2, 3, 4),
            1, 2, 3,
        ]);
        Assert.Empty(reader.Diagnostics);

        _ = await ReadAsync(reader);

        Assert.Equal(["ISOX5021", "ISOX5022", "ISOX5023", "ISOX5025", "ISOX5026"], reader.Diagnostics.Select(d => d.Code));
        Assert.All(reader.Diagnostics, d => Assert.Equal("TLG00001.BIN", d.Location.FilePath));
        Assert.Equal(
            "In the TimeLog 'TLG00001.BIN', records with damaged bytes skipped before them: 2, skipped bytes: 3; the first such record is at byte 22",
            reader.Diagnostics[0].Message);
        Assert.Equal(
            "In the TimeLog 'TLG00001.BIN', records with the same time as the record before them: 2; the first is at byte 22",
            reader.Diagnostics[1].Message);
        Assert.Equal("The TimeLog 'TLG00001.BIN' ends with bytes that hold no readable record and were not read: 3", reader.Diagnostics[4].Message);
    }

    [Fact]
    public async Task The_summary_follows_the_header_problems_and_does_not_change_earlier_lists()
    {
        await using var reader = await OpenAsync(
            """<TIM A="" D="4"><PTN A="" B="" C="" D=""/><DLV A="XYZ" B="" C="DET1"/></TIM>""",
            [.. Record(Day, [], 1, 2, 3, 4), .. Record(Day, [], 1, 2, 3, 4)]);
        var atOpen = reader.Diagnostics;
        var error = Assert.Throws<IsoXmlDiagnosticsException>(() => reader.ThrowIfErrors());

        _ = await ReadAsync(reader);

        Assert.Equal(["ISOX5020", "ISOX5022"], reader.Diagnostics.Select(d => d.Code));
        Assert.True(reader.HasErrors);
        _ = Assert.Single(atOpen);
        _ = Assert.Single(error.Diagnostics);
    }

    [Fact]
    public async Task The_summary_covers_the_records_read_when_reading_stops_early()
    {
        await using var reader = await OpenAsync(Header, [
            .. Record(Day, [], 1, 2, 3, 4),
            .. Record(Day, [], 1, 2, 3, 4),
            .. Record(Day, [], 1, 2, 3, 4),
        ]);

        var read = 0;
        await foreach (var record in reader.WithCancellation(Ct))
        {
            if (++read == 2)
            {
                break;
            }
        }

        var diagnostic = Assert.Single(reader.Diagnostics);
        Assert.Equal("In the TimeLog 'TLG00001.BIN', records with the same time as the record before them: 1; the first is at byte 20", diagnostic.Message);
    }

    [Fact]
    public async Task The_summary_is_made_when_the_reader_is_disposed_during_reading()
    {
        var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4), .. Record(Day, [], 1, 2, 3, 4), .. Record(Day, [], 1, 2, 3, 4)]);
        var enumerator = reader.GetAsyncEnumerator(Ct);
        Assert.True(await enumerator.MoveNextAsync());
        Assert.True(await enumerator.MoveNextAsync());

        await reader.DisposeAsync();
        var afterDispose = reader.Diagnostics;
        await enumerator.DisposeAsync();

        Assert.Equal("ISOX5022", Assert.Single(afterDispose).Code);
        Assert.Same(afterDispose, reader.Diagnostics);
    }

    [Fact]
    public async Task The_states_of_a_reader_are_read_once()
    {
        await using var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4)]);
        var states = reader.ReadStatesAsync(Ct);
        await foreach (var state in states)
        {
            _ = state;
        }

        _ = Assert.Throws<InvalidOperationException>(() => states.GetAsyncEnumerator(Ct));
    }

    [Fact]
    public async Task An_undamaged_file_has_no_diagnostics()
    {
        await using var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4), .. Record(Day.AddSeconds(1), [(0, 1)], 1, 2, 3, 4)]);

        _ = await ReadAsync(reader);

        Assert.Empty(reader.Diagnostics);
    }

    [Fact]
    public async Task Bytes_at_the_end_without_a_complete_time_are_unread()
    {
        await using var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4), 1, 2, 3]);

        Assert.False(reader.IsAtEnd);
        _ = Assert.Single(await ReadAsync(reader));

        Assert.True(reader.IsAtEnd);
        Assert.Equal(3, reader.UnreadBytes);
    }

    [Fact]
    public async Task Damaged_bytes_at_the_end_are_unread()
    {
        await using var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4), .. Enumerable.Repeat((byte)0xFF, 40)]);

        _ = Assert.Single(await ReadAsync(reader));

        Assert.Equal(40, reader.UnreadBytes);
    }

    [Fact]
    public async Task An_undamaged_file_has_no_unread_bytes()
    {
        await using var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4)]);

        _ = Assert.Single(await ReadAsync(reader));

        Assert.True(reader.IsAtEnd);
        Assert.Equal(0, reader.UnreadBytes);
    }

    [Fact]
    public async Task States_keep_the_values_before_an_invalid_index()
    {
        await using var reader = await OpenAsync(Header, [
            .. Record(Day, [(0, 1), (9, 2)], 1, 2, 3, 4),
            .. Record(Day.AddSeconds(1), [(1, 3)], 1, 2, 3, 4),
        ]);

        var states = new List<TimeLogState>();
        await foreach (var state in reader.ReadStatesAsync(Ct))
        {
            states.Add(state);
        }

        Assert.Equal(TimeLogIssue.InvalidValueIndex, states[0].Record.Issue);
        Assert.True(states[1].TryGetValue(reader.Header.ValueDefinitions[0], out var first));
        Assert.Equal(1, first);
        Assert.Equal(new GeoPosition(1e-7, 2e-7, 3), states[1].Position);
    }

    [Fact]
    public async Task Definitions_of_another_opening_are_not_found()
    {
        var set = await LoadAsync(Header, [.. Record(Day, [(0, 1)], 1, 2, 3, 4)]);
        var log = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        var again = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);

        var record = Assert.Single(await ReadAsync(log));

        Assert.True(record.TryGetValue(log.Header.ValueDefinitions[0], out _));
        Assert.False(record.TryGetValue(again.Header.ValueDefinitions[0], out _));
    }

    [Fact]
    public async Task Disposing_the_reader_stops_its_enumeration()
    {
        var bytes = new List<byte>();
        for (var i = 0; i < 1000; i++)
        {
            bytes.AddRange(Record(Day.AddSeconds(i), [], 1, 2, 3, 4));
        }

        var reader = await OpenAsync(Header, [.. bytes]);
        var enumerator = reader.GetAsyncEnumerator(Ct);
        Assert.True(await enumerator.MoveNextAsync());

        await reader.DisposeAsync();

        _ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await enumerator.MoveNextAsync());
        Assert.False(reader.IsAtEnd);

        var unstarted = await OpenAsync(Header, [.. bytes]);
        var notMoved = unstarted.GetAsyncEnumerator(Ct);
        await unstarted.DisposeAsync();
        _ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await notMoved.MoveNextAsync());
    }

    [Fact]
    public async Task Cancellation_is_noticed_at_the_next_record()
    {
        var bytes = new List<byte>();
        for (var i = 0; i < 1000; i++)
        {
            bytes.AddRange(Record(Day.AddSeconds(i), [], 1, 2, 3, 4));
        }

        await using var reader = await OpenAsync(Header, [.. bytes]);
        using var cancellation = new CancellationTokenSource();
        var enumerator = reader.GetAsyncEnumerator(cancellation.Token);
        Assert.True(await enumerator.MoveNextAsync());

        cancellation.Cancel();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await enumerator.MoveNextAsync());
        await enumerator.DisposeAsync();
    }

    [Fact]
    public async Task A_reader_is_read_once()
    {
        var set = await LoadAsync(Header, [.. Record(Day, [], 1, 2, 3, 4)]);
        var reader = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        _ = Assert.Single(await ReadAsync(reader));

        _ = Assert.Throws<InvalidOperationException>(() => reader.GetAsyncEnumerator(Ct));
        _ = Assert.Throws<InvalidOperationException>(() => reader.ReadStatesAsync(Ct));
        await reader.DisposeAsync();
        _ = Assert.Throws<ObjectDisposedException>(() => reader.GetAsyncEnumerator(Ct));
        _ = Assert.Throws<ObjectDisposedException>(() => reader.ReadStatesAsync(Ct));

        await using var again = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        _ = Assert.Single(await ReadAsync(again));
    }

    [Fact]
    public async Task Stopping_early_leaves_the_reader_not_at_the_end()
    {
        await using var reader = await OpenAsync(Header, [.. Record(Day, [], 1, 2, 3, 4), .. Record(Day.AddSeconds(1), [], 1, 2, 3, 4), 9]);

        await foreach (var record in reader.WithCancellation(Ct))
        {
            break;
        }

        Assert.False(reader.IsAtEnd);
        Assert.Equal(0, reader.UnreadBytes);
    }

    [Fact]
    public async Task Records_are_streamed_across_buffer_refills()
    {
        var bytes = new List<byte>();
        for (var i = 0; i < 10_000; i++)
        {
            bytes.AddRange(Record(Day.AddSeconds(i), [(0, i)], i, 2, 3, 4));
            if (i % 1000 == 999)
            {
                bytes.Add(0xEE);
            }
        }

        var log = await OpenAsync(Header, [.. bytes]);

        var records = await ReadAsync(log);

        Assert.Equal(10_000, records.Count);
        Assert.Equal(Enumerable.Range(0, 10_000), records.Select(r => r.Values[0].Value));
        Assert.Equal(9, records.Count(r => r.Issue == TimeLogIssue.SkippedBytes));
    }

    [Fact]
    public async Task Header_problems_that_allow_reading_are_listed()
    {
        var log = await OpenAsync(
            """<TIM A="2026-01-01T00:00:00" D="4"><PTN A="" B="" C="" D=""/><PTN A=""/><DLV A="XYZ" B="" C="DET1"/><DLV A="0074" B="5" C="DET2"/></TIM>""",
            [.. Record(Day, [(1, 8)], 1, 2, 3, 4)]);

        Assert.Equal(["ISOX5019", "ISOX5019", "ISOX5020", "ISOX5019"], log.Diagnostics.Select(d => d.Code));
        Assert.Null(log.Header.ValueDefinitions[0].Ddi);
        Assert.Equal("TLG00001.XML", log.Diagnostics[2].Location.FilePath);
        Assert.Equal("TIM/DLV[0]", log.Diagnostics[2].Location.ElementPath);
        Assert.Equal(8, Assert.Single(await ReadAsync(log)).Values[0].Value);
        Assert.True(log.HasErrors);
        _ = Assert.Throws<IsoXmlDiagnosticsException>(() => log.ThrowIfErrors());
    }

    [Fact]
    public async Task Relating_a_value_as_timelogs_md_shows_it_skips_a_definition_without_element()
    {
        var log = await OpenAsync(
            """<TIM A="2026-01-01T00:00:00" D="4"><PTN A="" B="" C="" D=""/><DLV A="0074" C=""/></TIM>""",
            [.. Record(Day, [(0, 8)], 1, 2, 3, 4)]);
        var value = Assert.Single(Assert.Single(await ReadAsync(log)).Values);
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);

        // As timelogs.md shows it.
        var source = set.TaskData.FindLoggedSource(value.Definition);
        var presentation = source?.ValuePresentation;
        double? shown = presentation?.GetDisplayValue(value.Value);

        Assert.Null(value.Definition.DeviceElementId);
        Assert.Null(shown);
        Assert.Equal(8, value.Value);
    }

    [Fact]
    public async Task A_header_without_errors_passes_the_check()
    {
        var log = await OpenAsync(Header, []);

        Assert.False(log.HasErrors);
        Assert.Same(log, log.ThrowIfErrors());
    }

    [Theory]
    [InlineData("E", "NaN")]
    [InlineData("E", "100")]
    [InlineData("A", "91")]
    [InlineData("D", "-1")]
    [InlineData("D", "16")]
    [InlineData("D", "05")]
    [InlineData("D", "+1")]
    [InlineData("G", " 7")]
    [InlineData("G", "255")]
    [InlineData("H", "4294967295")]
    [InlineData("I", "65535")]
    [InlineData("X", "1")]
    public async Task Invalid_or_unknown_fixed_position_values_are_ignored(string attribute, string value)
    {
        var log = await OpenAsync($"""<TIM A="" D="4"><PTN C="" {attribute}="{value}"/></TIM>""", []);

        Assert.Equal("ISOX5019", Assert.Single(log.Diagnostics).Code);
        Assert.Equal("--L------", Shape(log.Header.Position));
    }

    [Fact]
    public async Task Each_extra_position_is_reported_where_it_is()
    {
        var log = await OpenAsync("""<TIM A="" D="4"><PTN A="" B=""/><PTN A=""/><PTN B=""/></TIM>""", []);

        Assert.Equal(["TIM/PTN[1]", "TIM/PTN[2]"], log.Diagnostics.Select(d => d.Location.ElementPath));
        Assert.Equal("LL-------", Shape(log.Header.Position));
    }

    [Theory]
    [InlineData("""C="DET1" D="X" """, "PGN (D)")]
    [InlineData("""C="DET1" D="262144" """, "PGN (D)")]
    [InlineData("""C="DET1" D="61184" E="64" """, "PGN start bit (E)")]
    [InlineData("""C="DET1" D="61184" F="64" """, "PGN stop bit (F)")]
    [InlineData("""C="FRM1" """, "device element ID (C)")]
    public async Task Invalid_value_definitions_are_reported(string attributes, string what)
    {
        var log = await OpenAsync($"""<TIM A="" D="4"><DLV A="0001" B="" {attributes}/></TIM>""", []);

        var diagnostic = Assert.Single(log.Diagnostics);
        Assert.Equal("ISOX5020", diagnostic.Code);
        Assert.Contains(what, diagnostic.Message, StringComparison.Ordinal);
        _ = Assert.Single(log.Header.ValueDefinitions);
    }

    [Theory]
    [InlineData("G", "+12", "LL----F--")]
    [InlineData("E", "-0.0", "LL--F----")]
    [InlineData("D", "15", "LL-F-----")]
    [InlineData("C", "-5", "LLF------")]
    public async Task Fixed_position_values_follow_the_schema_lexical_rules(string attribute, string value, string shape)
    {
        await using var reader = await OpenAsync($"""<TIM A="" D="4"><PTN A="" B="" {attribute}="{value}"/></TIM>""", []);

        Assert.Empty(reader.Diagnostics);
        Assert.Equal(shape, Shape(reader.Header.Position));
    }

    [Fact]
    public async Task Namespace_declarations_are_not_position_fields()
    {
        var log = await OpenAsync("""<TIM A="" D="4"><PTN xmlns="" A="" B=""/></TIM>""", []);

        Assert.Empty(log.Diagnostics);
        Assert.Equal("LL-------", Shape(log.Header.Position));
    }

    [Fact]
    public async Task Values_beyond_the_first_256_are_reported()
    {
        var definitions = string.Concat(Enumerable.Repeat("""<DLV A="0001" C="DET1"/>""", 258));
        var log = await OpenAsync($"""<TIM A="" D="4"><PTN A="" B=""/>{definitions}</TIM>""", []);

        var diagnostic = Assert.Single(log.Diagnostics);
        Assert.Equal("ISOX5019", diagnostic.Code);
        Assert.Equal("TIM/DLV[256]", diagnostic.Location.ElementPath);
    }

    [Theory]
    [InlineData("<TIM")]
    [InlineData("""<TLG A="" D="4"/>""")]
    [InlineData("""<TIM A="" D="4"><PTN A="" B="" X=""/></TIM>""")]
    public async Task A_header_that_does_not_describe_the_records_cannot_be_opened(string header)
    {
        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => OpenAsync(header, []));
    }

    [Fact]
    public async Task A_malformed_header_message_gives_its_position()
    {
        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => OpenAsync("<TIM", []));

        Assert.Matches(@"^The TimeLog header '[^']+' is not well-formed XML at line 1(, position \d+)?\.$", ex.Message);
    }

    [Fact]
    public async Task A_header_nested_too_deep_cannot_be_opened()
    {
        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => OpenAsync("<TIM>" + TestText.Nested(256) + "</TIM>", []));

        Assert.Matches("^The TimeLog header '[^']+' nests elements more than 256 levels deep", ex.Message);
    }

    [Fact]
    public async Task A_missing_file_or_a_foreign_timelog_cannot_be_opened()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        store.SetFile("TLG00001.XML", Encoding.UTF8.GetBytes(Header));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var missing = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct));
        Assert.Contains("TLG00001.BIN", missing.Message, StringComparison.Ordinal);
        _ = await Assert.ThrowsAsync<ArgumentException>(() => set.OpenTimeLogAsync(new IsoTimeLog { FileName = "TLG00001", Type = IsoTimeLogType.Binary }, Ct));
    }

    [Fact]
    public async Task A_timelog_without_a_file_name_is_a_problem_of_the_data()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
            + """<TSK A="TSK1" G="1"><TLG C="1"/></TSK></ISO11783_TaskData>"""));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct));

        Assert.Equal("The TimeLog has no file name.", ex.Message);
        Assert.Equal("ISO11783_TaskData/TSK[0]/TLG[0]", ex.Location!.ElementPath);
    }

    [Fact]
    public async Task A_timelog_without_a_type_is_a_problem_of_the_data()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
            + """<TSK A="TSK1" G="1"><TLG A="TLG00001"/></TSK></ISO11783_TaskData>"""));
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var ex = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct));

        Assert.Equal("The TimeLog 'TLG00001' has no type.", ex.Message);
        Assert.Equal("ISO11783_TaskData/TSK[0]/TLG[0]", ex.Location!.ElementPath);
    }

    [Fact]
    public async Task The_length_of_the_binary_file_gives_the_progress_of_reading()
    {
        byte[] binary = [.. Record(Day, [(0, 1)], 1, 2, 3, 4), .. Record(Day.AddSeconds(1), [(0, 2), (1, 3)], 1, 2, 3, 4)];
        await using var log = await OpenAsync(Header, binary);

        var records = await ReadAsync(log);

        Assert.Equal(binary.Length, log.Length);
        Assert.Equal([0.0, 25.0 / binary.Length], records.Select(r => (double)r.ByteOffset / log.Length!.Value));
    }

    [Fact]
    public async Task A_timelog_written_into_the_set_has_its_length()
    {
        var set = await LoadAsync(Header, []);
        var task = set.TaskData.Tasks[0];
        var header = new TimeLogHeader([new TimeLogValueDefinition(new IsoDdi(0x0043), new IsoId("DET", 1))]);
        await using (var pending = set.CreateTimeLog(task, header))
        {
            var entry = new TimeLogEntry { Time = Day };
            entry.Values.Add(header.ValueDefinitions[0], 1);
            await pending.WriteAsync(entry, Ct);
            _ = await pending.CommitAsync(Ct);
        }

        await using var log = await set.OpenTimeLogAsync(task.TimeLogs[^1], Ct);

        Assert.Equal(6 + 1 + 5, log.Length);
    }

    [Fact]
    public async Task A_timelog_of_another_set_cannot_be_opened()
    {
        var set = await LoadAsync(Header, []);
        var other = await LoadAsync(Header, []);

        _ = await Assert.ThrowsAsync<ArgumentException>(() => set.OpenTimeLogAsync(other.TaskData.Tasks[0].TimeLogs[0], Ct));
    }

    [Fact]
    public async Task Only_binary_timelogs_can_be_opened()
    {
        var set = await LoadAsync(Header, []);
        var timeLog = set.TaskData.Tasks[0].TimeLogs[0];
        timeLog.Type = (IsoTimeLogType)2;

        var error = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(timeLog, Ct));
        Assert.Contains("type 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reader_reads_the_binary_file_as_it_is_when_reading_starts()
    {
        var set = await LoadAsync(Header, [.. Record(Day, [], 1, 2, 3, 4)]);
        await using var reader = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);

        set.Files.Set("TLG00001.BIN", [.. Record(Day, [], 1, 2, 3, 4), .. Record(Day.AddSeconds(1), [], 1, 2, 3, 4)]);

        Assert.Equal(2, (await ReadAsync(reader)).Count);
    }

    [Fact]
    public async Task A_binary_file_removed_after_opening_is_not_read()
    {
        var set = await LoadAsync(Header, [.. Record(Day, [], 1, 2, 3, 4)]);
        await using var reader = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);

        Assert.True(set.Files.Remove("TLG00001.BIN"));

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => ReadAsync(reader));
    }

    [Fact]
    public async Task A_timelog_without_its_binary_file_cannot_be_opened()
    {
        var set = await LoadAsync(Header, []);

        Assert.True(set.Files.Remove("TLG00001.BIN"));

        _ = await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct));
    }

    [Fact]
    public async Task A_timelog_is_read_from_a_folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "isoxml-tlg-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "TASKDATA.XML"), TaskData);
            File.WriteAllText(Path.Combine(folder, "TLG00001.XML"), Header);
            File.WriteAllBytes(Path.Combine(folder, "TLG00001.BIN"), [.. Record(Day, [(0, 3)], 1, 2, 3, 4)]);
            var set = (await TaskDataSet.LoadAsync(folder, cancellationToken: Ct)).TaskDataSet;

            var log = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);

            Assert.Equal(3, Assert.Single(await ReadAsync(log)).Values[0].Value);
            Assert.Equal(new FileInfo(Path.Combine(folder, "TLG00001.BIN")).Length, log.Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Validation_reports_what_opening_finds_in_the_header()
    {
        var set = await LoadAsync("""<TIM A="" D="4"><PTN A="" B=""/><DLV A="43" B="" C="DET1"/></TIM>""", []);

        var validation = await set.ValidateAsync(cancellationToken: Ct);
        await using var reader = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);

        var reported = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.InvalidTimeLogValueDefinition);
        Assert.Equal(Assert.Single(reader.Diagnostics).Message, reported.Message);
        Assert.Equal("TLG00001.XML", reported.Location.FilePath);
    }

    [Theory]
    [InlineData("<TIM A=\"\" D=\"4\"><PTN A=\"\"", "not well-formed XML")]
    [InlineData("<TLG/>", "root element 'TLG' instead of TIM")]
    [InlineData("<TIM A=\"\" D=\"4\"><PTN A=\"\" Z=\"\"/></TIM>", "PTN.Z, whose size in a record is not known")]
    public async Task Validation_reports_a_header_that_opening_refuses(string header, string reason)
    {
        var set = await LoadAsync(header, []);

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var reported = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.TimeLogHeaderNotRead);
        Assert.Equal(DiagnosticSeverity.Error, reported.Severity);
        Assert.Equal("TLG00001.XML", reported.Location.FilePath);
        Assert.StartsWith("The TimeLog header 'TLG00001.XML' cannot be read (", reported.Message, StringComparison.Ordinal);
        Assert.Contains(reason, reported.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<IsoXmlFormatException>(() => set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct));
    }

    [Fact]
    public async Task Validation_names_a_header_in_a_folder_as_loading_does()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA/TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        store.SetFile("TASKDATA/TLG00001.XML", Encoding.UTF8.GetBytes("<TLG/>"));
        store.SetFile("TASKDATA/TLG00001.BIN", Array.Empty<byte>());
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        var reported = Assert.Single(validation.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.TimeLogHeaderNotRead);
        Assert.Equal("TASKDATA/TLG00001.XML", reported.Location.FilePath);
        Assert.Equal(
            "The TimeLog header 'TLG00001.XML' cannot be read (The file has the root element 'TLG' instead of TIM (without a namespace)); its TimeLog cannot be opened",
            reported.Message);
    }

    [Fact]
    public async Task Validation_leaves_a_missing_header_to_the_missing_file()
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(TaskData));
        store.SetFile("TLG00001.BIN", Array.Empty<byte>());
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        var validation = await set.ValidateAsync(cancellationToken: Ct);

        Assert.Equal(["ISOX5013"], validation.Diagnostics.Select(d => d.Code));
    }

    [Fact]
    public async Task Headers_are_read_in_one_pass_without_binary_files_and_a_bad_one_does_not_stop_the_rest()
    {
        var taskData =
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
            + """<TSK A="TSK1" G="1"><TLG A="TLG00001" C="1"/><TLG A="TLG00002" C="1"/><TLG A="TLG00003" C="1"/><TLG A="TLG00004" C="1"/></TSK></ISO11783_TaskData>""";
        using var zip = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string content)
            {
                using var entry = archive.CreateEntry(name).Open();
                var bytes = Encoding.UTF8.GetBytes(content);
                entry.Write(bytes, 0, bytes.Length);
            }

            Add("TASKDATA/TASKDATA.XML", taskData);
            Add("TASKDATA/TLG00001.XML", Header); // no .BIN
            Add("TASKDATA/TLG00002.XML", "<TLG/>");
            Add("TASKDATA/TLG00004.XML", Header);
            Add("TASKDATA/TLG00004.BIN", string.Empty);
        }

        zip.Position = 0;
        var set = (await TaskDataSet.LoadAsync(zip, cancellationToken: Ct)).TaskDataSet;
        var timeLogs = set.TaskData.Tasks[0].TimeLogs;

        var results = new List<TimeLogHeaderResult>();
        await foreach (var read in set.ReadTimeLogHeadersAsync(timeLogs, Ct))
        {
            results.Add(read);
        }

        Assert.Equal(timeLogs, results.Select(r => r.TimeLog));
        Assert.Equal([2, 0, 0, 2], results.Select(r => r.Header?.ValueDefinitions.Count ?? 0));
        Assert.Empty(results[0].Diagnostics);
        Assert.Equal(["ISOX5032"], results[1].Diagnostics.Select(d => d.Code));
        Assert.Equal(["ISOX5013"], results[2].Diagnostics.Select(d => d.Code));
        Assert.Same(timeLogs[2], results[2].Diagnostics[0].Element);
        Assert.True(results[1].HasErrors);
        Assert.Throws<IsoXmlDiagnosticsException>(() => results[1].ThrowIfErrors());
        Assert.Same(results[0], results[0].ThrowIfErrors());

        // Reported as validation reports them.
        var validation = await set.ValidateAsync(cancellationToken: Ct);
        foreach (var reported in results.SelectMany(r => r.Diagnostics))
        {
            Assert.Contains(validation.Diagnostics, d => d.Descriptor == reported.Descriptor && d.Message == reported.Message && d.Location.FilePath == reported.Location.FilePath);
        }
    }

    [Fact]
    public async Task Reading_headers_checks_the_TimeLogs_before_it_starts()
    {
        var set = await LoadAsync(Header, []);
        var other = await LoadAsync(Header, []);

        Assert.Throws<ArgumentNullException>(() => set.ReadTimeLogHeadersAsync(null!, Ct));
        Assert.Throws<ArgumentException>(() => set.ReadTimeLogHeadersAsync([null!], Ct));
        Assert.Throws<ArgumentException>(() => set.ReadTimeLogHeadersAsync(other.TaskData.Tasks[0].TimeLogs, Ct));
        Assert.Throws<ArgumentException>(() => set.ReadTimeLogHeadersAsync([new IsoTimeLog { FileName = "TLG00001" }], Ct));
    }

    [Fact]
    public async Task A_TimeLog_without_a_file_name_or_of_another_type_gives_no_header_and_says_why()
    {
        var set = await LoadAsync(Header, []);
        var task = set.TaskData.Tasks[0];
        task.TimeLogs.Add(new IsoTimeLog { FileName = "TLG00002", Type = (IsoTimeLogType)2 });
        task.TimeLogs.Add(new IsoTimeLog { Type = IsoTimeLogType.Binary });

        var results = new List<TimeLogHeaderResult>();
        await foreach (var read in set.ReadTimeLogHeadersAsync(task.TimeLogs, Ct))
        {
            results.Add(read);
        }

        Assert.NotNull(results[0].Header);
        Assert.Null(results[1].Header);
        Assert.Equal(
            "The TimeLog header 'TLG00002.XML' cannot be read (the TimeLog has the type 2; the standard defines only type 1 (binary)); its TimeLog cannot be opened",
            Assert.Single(results[1].Diagnostics).Message);
        Assert.Null(results[2].Header);
        Assert.Equal("Required attribute IsoTimeLog.FileName (TLG.A) has no value", Assert.Single(results[2].Diagnostics).Message);
        Assert.Same(task.TimeLogs[2], results[2].Diagnostics[0].Element);
    }

    [Fact]
    public async Task Headers_of_a_zip_removed_after_loading_are_reported_and_not_thrown()
    {
        var path = Path.Combine(Path.GetTempPath(), "isoxml-headers-" + Guid.NewGuid().ToString("N") + ".zip");
        File.WriteAllBytes(path, ZipOf(("TASKDATA.XML", TaskData), ("TLG00001.XML", Header), ("TLG00001.BIN", string.Empty)));
        var set = (await TaskDataSet.LoadAsync(path, cancellationToken: Ct)).TaskDataSet;
        File.Delete(path);

        var results = await ReadAllHeadersAsync(set, set.TaskData.Tasks[0].TimeLogs);
        var validation = await set.ValidateAsync(cancellationToken: Ct);

        Assert.Equal("ISOX5032", Assert.Single(Assert.Single(results).Diagnostics).Code);
        Assert.Contains(validation.Diagnostics, d => d.Code == "ISOX5032");
    }

    [Fact]
    public async Task A_header_the_set_cannot_use_is_reported_as_unavailable()
    {
        var set = (await TaskDataSet.LoadAsync(
            new DeclaringSource(Encoding.UTF8.GetBytes(TaskData), "TLG00001.XML", Encoding.UTF8.GetBytes(Header), declaredLength: 2),
            new LoadOptions { Detach = true },
            Ct)).TaskDataSet;

        var read = Assert.Single(await ReadAllHeadersAsync(set, set.TaskData.Tasks[0].TimeLogs));

        Assert.Null(read.Header);
        Assert.Contains(read.Diagnostics, d => d.Code == "ISOX5004");
    }

    [Fact]
    public async Task Stopping_early_releases_the_zip_and_a_TimeLog_given_twice_is_read_twice()
    {
        var path = Path.Combine(Path.GetTempPath(), "isoxml-headers-" + Guid.NewGuid().ToString("N") + ".zip");
        File.WriteAllBytes(path, ZipOf(("TASKDATA.XML", TaskData), ("TLG00001.XML", Header), ("TLG00001.BIN", string.Empty)));
        try
        {
            var set = (await TaskDataSet.LoadAsync(path, cancellationToken: Ct)).TaskDataSet;
            var timeLog = set.TaskData.Tasks[0].TimeLogs[0];

            Assert.Equal(2, (await ReadAllHeadersAsync(set, [timeLog, timeLog])).Count(r => r.Header is not null));
            await foreach (var read in set.ReadTimeLogHeadersAsync([timeLog, timeLog], Ct))
            {
                Assert.NotNull(read.Header);
                break;
            }

            File.Delete(path);
            Assert.False(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Reading_headers_stops_when_cancelled()
    {
        var set = await LoadAsync(Header, []);
        var timeLog = set.TaskData.Tasks[0].TimeLogs[0];
        using var cancel = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var read in set.ReadTimeLogHeadersAsync([timeLog, timeLog], cancel.Token))
            {
                cancel.Cancel();
            }
        });
    }

    [Fact]
    public async Task Headers_of_TimeLogs_written_in_code_are_read_from_memory()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        var task = new IsoTask { Id = new IsoId("TSK", 1), Status = IsoTaskStatus.Planned };
        set.TaskData.Tasks.Add(task);
        var header = new TimeLogHeader([new TimeLogValueDefinition(new IsoDdi(0x0043), IsoId.Parse("DET1"))]);
        await using (var log = set.CreateTimeLog(task, header))
        {
            await log.CommitAsync(Ct);
        }

        await using var headers = set.ReadTimeLogHeadersAsync(task.TimeLogs, Ct).GetAsyncEnumerator(Ct);
        Assert.True(await headers.MoveNextAsync());
        Assert.Equal(new IsoDdi(0x0043), Assert.Single(headers.Current.Header!.ValueDefinitions).Ddi);
        Assert.False(await headers.MoveNextAsync());
    }

    // As an old AGCO terminal writes it: the header gives the first record's time and position, with an exponent, and the
    // last record ends before its count of values.
    private const string FilledHeader =
        """<TIM A="2026-12-05T08:00:00" D="4" B="2026-12-05T08:00:02"><PTN A="4.750000E+01" B="8.500000E+00" D="4"/><DLV A="0043" B="" C="DET1"/><DLV A="0074" B="" C="DET1"/></TIM>""";

    private static readonly byte[] FullRecords =
    [
        .. FullRecord(Day.AddHours(8), 475_000_000, (0, 5), (1, 6)),
        .. FullRecord(Day.AddHours(8).AddSeconds(1), 475_000_010, (1, 7)),
        .. FullRecord(Day.AddHours(8).AddSeconds(2), 475_000_020).Take(30),
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Before_version_3_records_that_hold_every_position_field_are_read_so_whatever_the_header_says(int version)
    {
        var set = await LoadAsync(FilledHeader, FullRecords, version);
        await using var log = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);

        var warning = Assert.Single(log.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.TimeLogHeaderNotFollowed);
        Assert.Equal(["TLG00001.XML", version], warning.Arguments);
        Assert.Equal("TLG00001.XML", warning.Location.FilePath);
        Assert.Equal("LLLLLLLLL", Shape(log.Header.Position));

        var records = await ReadAsync(log);

        Assert.Equal([47.5, 47.500001, 47.500002], records.Select(r => r.Position!.Value.Latitude));
        Assert.Equal([TimeLogIssue.None, TimeLogIssue.None, TimeLogIssue.Truncated], records.Select(r => r.Issue));
        Assert.Equal(0, log.UnreadBytes);
        var first = records[0];
        Assert.Equal(Day.AddHours(8), first.Time);
        Assert.Equal(new GeoPosition(47.5, 8.5, 432_100), first.Position);
        Assert.Equal(IsoPositionStatus.RtkFixedInteger, first.PositionStatus);
        Assert.Equal(1.5, first.Pdop);
        Assert.Equal(0.8, first.Hdop);
        Assert.Equal((byte)12, first.Satellites);
        Assert.Equal(new DateTime(2026, 12, 5, 7, 0, 0, DateTimeKind.Utc), first.GpsUtcTime);
        Assert.True(first.TryGetValue(log.Header.ValueDefinitions[1], out var value));
        Assert.Equal(6, value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task In_other_versions_the_header_is_followed(int version)
    {
        var set = await LoadAsync(FilledHeader, FullRecords, version);

        await AssertFollowsHeaderAsync(set, "---F-----");
    }

    [Theory]
    [InlineData("""<TIM A="" D="4"><PTN A="47.5" B="8.5" D="4"/><DLV A="0043" B="" C="DET1"/><DLV A="0074" B="" C="DET1"/></TIM>""", "FF-F-----")]
    [InlineData("""<TIM A="2026-12-05T08:00:00" D="4"><PTN A="47.5" B="8.5" D=""/><DLV A="0043" B="" C="DET1"/><DLV A="0074" B="" C="DET1"/></TIM>""", "FF-L-----")]
    [InlineData("""<TIM A="2026-12-05T08:00:00" D="4"><DLV A="0043" B="" C="DET1"/><DLV A="0074" B="" C="DET1"/></TIM>""", "---------")]
    [InlineData("""<TIM A="2026-12-05T08:00:00" D="4"><PTN A="47.5" B="8.5" C="" D="4"/><DLV A="0043" B="" C="DET1"/><DLV A="0074" B="" C="DET1"/></TIM>""", "FFLF-----")]
    [InlineData("""<TIM A="2026-12-05T08:00:00" D="4"><PTN A="47.5" B="8.5"/><DLV A="0043" B="" C="DET1"/><DLV A="0074" B="" C="DET1"/></TIM>""", "FF-------")]
    public async Task Before_version_3_a_header_that_leaves_something_to_the_records_is_followed(string header, string shape)
    {
        var set = await LoadAsync(header, FullRecords, version: 1);

        await AssertFollowsHeaderAsync(set, shape);
    }

    [Fact]
    public async Task Before_version_3_a_filled_header_is_followed_if_the_records_fit_it()
    {
        // The time, the count and the values only: the position really is the header's.
        const string Fixed = """<TIM A="2026-12-05T08:00:00" D="4"><PTN A="47.5" B="8.5" D="4"/><DLV A="0043" B="" C="DET1"/></TIM>""";
        byte[] records = [.. Enumerable.Range(0, 20).SelectMany(i => new byte[][] { Time(Day.AddSeconds(i)), [1, 0], Int32(i) }.SelectMany(b => b))];
        var set = await LoadAsync(Fixed, records, version: 1);
        await using var log = await AssertFollowsHeaderAsync(set, "FF-F-----");

        var read = await ReadAsync(log);

        Assert.Equal(20, read.Count);
        Assert.All(read, r => Assert.Equal(new GeoPosition(47.5, 8.5), r.Position));
    }

    [Fact]
    public void Tells_from_the_first_record_whether_it_holds_every_position_field()
    {
        var record = FullRecord(Day.AddHours(8), 475_000_000, (0, 5), (1, 6));
        var next = Time(Day.AddHours(8).AddSeconds(1));
        static bool Fits(params byte[][] parts) => TimeLogFormat.StartsWithEveryField(new ArraySegment<byte>([.. parts.SelectMany(p => p)]), 2);
        byte[] With(int at, params byte[] bytes) => [.. record.Take(at), .. bytes, .. record.Skip(at + bytes.Length)];

        Assert.True(Fits(record));
        Assert.True(Fits(record, next));
        Assert.True(Fits(With(6, Int32(int.MaxValue)), next));
        Assert.True(Fits(FullRecord(Day, 0), Time(Day)));

        Assert.False(Fits());
        Assert.False(Fits([.. record.Take(30)]));
        Assert.False(Fits([.. record.Take(record.Length - 1)]));
        Assert.False(Fits(record, [.. next.Take(5)]));
        Assert.False(Fits(record, Time(Day.AddDays(-1))));
        Assert.False(Fits(record, Time(Day.AddDays(4))));
        Assert.False(Fits(With(0, Int32(86_400_000)), next));
        Assert.False(Fits(With(6, Int32(900_000_001)), next));
        Assert.False(Fits(With(10, Int32(-1_800_000_001)), next));
        Assert.False(Fits(With(18, 16), next));
        Assert.False(Fits(With(31, 2), next));
    }

    private static async Task<TimeLogReader> AssertFollowsHeaderAsync(TaskDataSet set, string shape)
    {
        var log = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        Assert.Equal(shape, Shape(log.Header.Position));
        Assert.DoesNotContain(log.Diagnostics, d => d.Descriptor == IsoXmlDiagnostics.TimeLogHeaderNotFollowed);
        return log;
    }

    /// <summary>A record with every position field: 432,100 mm, status 4, PDOP 1.5, HDOP 0.8, 12 satellites, an hour behind in UTC.</summary>
    private static byte[] FullRecord(DateTime time, int north, params (byte Index, int Value)[] values) =>
    [
        .. Time(time),
        .. Int32(north),
        .. Int32(85_000_000),
        .. Int32(432_100),
        4,
        .. UInt16(15),
        .. UInt16(8),
        12,
        .. Time(time.AddHours(-1)),
        (byte)values.Length,
        .. values.SelectMany(v => new[] { v.Index }.Concat(Int32(v.Value))),
    ];

    private static async Task<List<TimeLogHeaderResult>> ReadAllHeadersAsync(TaskDataSet set, IEnumerable<IsoTimeLog> timeLogs)
    {
        var results = new List<TimeLogHeaderResult>();
        await foreach (var read in set.ReadTimeLogHeadersAsync(timeLogs, Ct))
        {
            results.Add(read);
        }

        return results;
    }

    private static byte[] ZipOf(params (string Name, string Content)[] files)
    {
        using var zip = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                var bytes = Encoding.UTF8.GetBytes(content);
                entry.Write(bytes, 0, bytes.Length);
            }
        }

        return zip.ToArray();
    }

    private static async Task<TaskDataSet> LoadAsync(string header, byte[] binary, int version = 4)
    {
        var store = new MemoryTaskDataStore();
        var taskData = new StringBuilder(TaskData).Replace("VersionMajor=\"4\"", FormattableString.Invariant($"VersionMajor=\"{version}\"")).ToString();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(taskData));
        store.SetFile("TLG00001.XML", Encoding.UTF8.GetBytes(header));
        store.SetFile("TLG00001.BIN", binary);
        return (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
    }

    private static async Task<TimeLogReader> OpenAsync(string header, byte[] binary)
    {
        var set = await LoadAsync(header, binary);
        return await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
    }

    private static async Task<List<TimeLogRecord>> ReadAsync(TimeLogReader reader)
    {
        var records = new List<TimeLogRecord>();
        await foreach (var record in reader.WithCancellation(Ct))
        {
            records.Add(record);
        }

        return records;
    }

    /// <summary>A record for <see cref="Header"/>: time, north, east, up, status, then the values.</summary>
    private static byte[] Record(DateTime time, (byte Index, int Value)[] values, int north, int east, int up, byte status) =>
    [
        .. Time(time),
        .. Int32(north),
        .. Int32(east),
        .. Int32(up),
        status,
        (byte)values.Length,
        .. values.SelectMany(v => new[] { v.Index }.Concat(Int32(v.Value))),
    ];

    private static byte[] Time(DateTime time) =>
        [.. Int32((int)time.TimeOfDay.TotalMilliseconds), .. UInt16((ushort)(time.Date - new DateTime(1980, 1, 1)).TotalDays)];

    /// <summary>The states of the position fields A to I: L logged, F fixed, - absent.</summary>
    internal static string Shape(TimeLogPositionLayout p) => string.Concat(
        new[] { p.Latitude.State, p.Longitude.State, p.Altitude.State, p.PositionStatus.State, p.Pdop.State, p.Hdop.State, p.Satellites.State, p.GpsUtcTime.State, p.GpsUtcDate.State }
            .Select(state => state switch { TimeLogFieldState.Logged => 'L', TimeLogFieldState.Fixed => 'F', _ => '-' }));

    /// <summary>A source whose streams return at most 7 bytes per read.</summary>
    private sealed class TrickleSource(MemoryTaskDataStore store) : ITaskDataSource
    {
        public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default) =>
            store.ListFilesAsync(cancellationToken);

        public async ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
            new TrickleStream(await store.OpenReadAsync(path, cancellationToken));
    }

    private sealed class TrickleStream(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 7));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, Math.Min(count, 7), cancellationToken);

#if NET
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer[..Math.Min(buffer.Length, 7)], cancellationToken);
#endif

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private static byte[] Int32(int value) => BitConverter.GetBytes(value);

    private static byte[] UInt16(ushort value) => BitConverter.GetBytes(value);

    private sealed class DeclaringSource(byte[] taskData, string name, byte[] content, long declaredLength) : ITaskDataSource
    {
        public ValueTask<IReadOnlyList<TaskDataFile>> ListFilesAsync(CancellationToken cancellationToken = default) =>
            new([new TaskDataFile("TASKDATA.XML", taskData.Length), new TaskDataFile(name, declaredLength)]);

        public ValueTask<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
            new(new MemoryStream(path == "TASKDATA.XML" ? taskData : content));
    }
}
