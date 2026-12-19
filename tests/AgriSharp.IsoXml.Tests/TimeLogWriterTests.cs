using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Storage;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Writing TimeLogs: headers, records and adding them to a set.</summary>
public sealed class TimeLogWriterTests
{
    private static readonly DateTime Day = new(2026, 12, 6);

    private static readonly TimeLogPositionLayout Gnss = new()
    {
        Latitude = TimeLogField.Logged,
        Longitude = TimeLogField.Logged,
        Altitude = TimeLogField.Logged,
        PositionStatus = TimeLogField.Logged,
        Pdop = TimeLogField.Logged,
        Satellites = TimeLogField.Logged,
        GpsUtcTime = TimeLogField.Logged,
        GpsUtcDate = TimeLogField.Logged,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Written_records_read_back_as_written()
    {
        var (set, task) = NewSet();
        var header = new TimeLogHeader([Definition(0x0043, 1), Definition(0x0074, 2)], Gnss);
        var entry = new TimeLogEntry
        {
            Time = Day.AddHours(8),
            Position = new GeoPosition(47.5, 8.5, 432_100),
            PositionStatus = IsoPositionStatus.RtkFixedInteger,
            Pdop = 1.2,
            Satellites = 12,
            GpsUtcTime = new DateTime(2026, 12, 6, 7, 0, 0, 250, DateTimeKind.Utc),
        };
        entry.Values.Add(header.ValueDefinitions[1], 5);

        await using (var log = set.CreateTimeLog(task, header))
        {
            await log.WriteAsync(entry, Ct);
            entry.Time = entry.Time.AddSeconds(1);
            entry.Position = new GeoPosition(-47.5, -8.5, -1000);
            entry.Values.Clear();
            entry.Values.Add(header.ValueDefinitions[0], -7);
            entry.Values.Add(header.ValueDefinitions[1], int.MaxValue);
            await log.WriteAsync(entry, Ct);
            _ = await log.CommitAsync(Ct);
        }

        await using var reader = await set.OpenTimeLogAsync(task.TimeLogs[0], Ct);
        var records = await ReadAsync(reader);

        Assert.Empty(reader.Diagnostics);
        Assert.Equal(2, records.Count);
        var first = records[0];
        Assert.Equal(Day.AddHours(8), first.Time);
        Assert.Equal(new GeoPosition(47.5, 8.5, 432_100), first.Position);
        Assert.Equal(IsoPositionStatus.RtkFixedInteger, first.PositionStatus);
        Assert.Equal(1.2, first.Pdop);
        Assert.Null(first.Hdop);
        Assert.Equal((byte)12, first.Satellites);
        Assert.Equal(new DateTime(2026, 12, 6, 7, 0, 0, 250, DateTimeKind.Utc), first.GpsUtcTime);
        Assert.Equal(["DLV 1: DDI 0074 (DET2) = 5"], first.Values.Select(v => v.ToString()));
        Assert.Equal(new GeoPosition(-47.5, -8.5, -1000), records[1].Position);
        Assert.Equal([-7, int.MaxValue], records[1].Values.Select(v => v.Value));
        Assert.Equal(TimeLogIssue.None, records[1].Issue);
    }

    [Fact]
    public async Task A_record_that_could_pass_the_memory_limit_is_refused_and_the_rest_can_be_committed()
    {
        var (set, task) = NewSet();
        await using var log = set.CreateTimeLog(task, new TimeLogHeader([Definition(0x0043, 1)], Gnss));
        await log.WriteAsync(Entry(Day), Ct);
        var written = log.BytesWritten;
        log.MaxBytes = written + TimeLogFormat.MaxRecordSize - 1;

        var ex = await Assert.ThrowsAsync<IsoXmlLimitExceededException>(() => log.WriteAsync(Entry(Day.AddSeconds(1)), Ct).AsTask());

        Assert.Equal(log.MaxBytes, ex.Limit);
        Assert.Equal(written, log.BytesWritten);
        var timeLog = await log.CommitAsync(Ct);
        Assert.Equal(written, (long?)timeLog.FileLength);
    }

    [Fact]
    public async Task Committing_adds_the_time_log_and_its_files()
    {
        var (set, task) = NewSet();
        var header = new TimeLogHeader([Definition(0x0043, 1)], Gnss);

        await using var log = set.CreateTimeLog(task, header);
        await log.WriteAsync(Entry(Day), Ct);
        var timeLog = await log.CommitAsync(Ct);

        Assert.Same(timeLog, Assert.Single(task.TimeLogs));
        Assert.Equal("TLG00001", timeLog.FileName);
        Assert.Equal(IsoTimeLogType.Binary, timeLog.Type);
        Assert.Equal(6 + 4 + 4 + 4 + 1 + 2 + 1 + 4 + 2 + 1, (long?)timeLog.FileLength);
        Assert.Equal(timeLog.FileLength, (uint?)set.Files.Find("TLG00001.BIN")!.Length);
        Assert.True(set.Files.Contains("TLG00001.XML"));
        var save = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);
        Assert.Empty(save.Diagnostics);
    }

    [Fact]
    public async Task A_time_log_that_is_not_committed_leaves_the_set_unchanged()
    {
        var (set, task) = NewSet();

        await using (var log = set.CreateTimeLog(task, new TimeLogHeader([], Gnss)))
        {
            await log.WriteAsync(Entry(Day), Ct);
        }

        Assert.Empty(task.TimeLogs);
        Assert.Empty(set.Files);
    }

    [Fact]
    public async Task A_committed_time_log_cannot_be_written_or_committed_again()
    {
        var (set, task) = NewSet();
        await using var log = set.CreateTimeLog(task, new TimeLogHeader([], Gnss));
        _ = await log.CommitAsync(Ct);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => log.WriteAsync(Entry(Day), Ct).AsTask());
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => log.CommitAsync(Ct));
        Assert.Equal(0u, Assert.Single(task.TimeLogs).FileLength);
    }

    [Fact]
    public async Task Committing_takes_the_number_after_the_highest_in_use()
    {
        var (set, task) = NewSet();
        task.TimeLogs.Add(new IsoTimeLog { FileName = "tlg00001", Type = IsoTimeLogType.Binary });
        set.Files.Set("TLG00004.BIN", [1]);
        set.Files.Set("TLGX0009.BIN", [1]);
        var header = new TimeLogHeader([], Gnss);

        await using var log = set.CreateTimeLog(task, header);
        var timeLog = await log.CommitAsync(Ct);

        Assert.Equal("TLG00005", timeLog.FileName);
        Assert.Equal(1, set.Files.Find("TLG00004.BIN")!.Length);
    }

    [Fact]
    public async Task After_TLG99999_the_lowest_free_name_is_taken()
    {
        var (set, task) = NewSet();
        task.TimeLogs.Add(new IsoTimeLog { FileName = "TLG00001", Type = IsoTimeLogType.Binary });
        task.TimeLogs.Add(new IsoTimeLog { FileName = "TLG99999", Type = IsoTimeLogType.Binary });

        await using var log = set.CreateTimeLog(task, new TimeLogHeader([], Gnss));

        Assert.Equal("TLG00002", (await log.CommitAsync(Ct)).FileName);
    }

    [Fact]
    public async Task Only_tasks_of_the_set_get_time_logs()
    {
        var (set, task) = NewSet();
        var header = new TimeLogHeader([], Gnss);

        _ = Assert.Throws<ArgumentException>(() => set.CreateTimeLog(new IsoTask(), header));

        await using var log = set.CreateTimeLog(task, header);
        _ = set.TaskData.Tasks.Remove(task);
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => log.CommitAsync(Ct));
        Assert.Empty(set.Files);
    }

    [Fact]
    public async Task The_header_is_written_as_the_schema_defines_it()
    {
        var header = new TimeLogHeader(
            [Definition(0x0043, 1), new TimeLogValueDefinition(new IsoDdi(0xDFFF), IsoId.Parse("DET-2")) { Pgn = 61184, PgnStartBit = 0, PgnStopBit = 15 }],
            new TimeLogPositionLayout
            {
                Latitude = TimeLogField.Logged,
                Longitude = TimeLogField.Fixed(8.123456789012),
                Altitude = TimeLogField.Fixed(-500L),
                PositionStatus = TimeLogField.Fixed(IsoPositionStatus.ManualInput),
                Hdop = TimeLogField.Fixed(0.00001),
                GpsUtcDate = TimeLogField.Fixed(new DateTime(1980, 1, 2, 0, 0, 0, DateTimeKind.Utc)),
            });

        using var stream = new MemoryStream();
        await header.WriteXmlAsync(stream, Ct);

        Assert.Equal(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n"
            + "<TIM A=\"\" D=\"4\">\r\n"
            + "  <PTN A=\"\" B=\"8.123456789\" C=\"-500\" D=\"7\" F=\"0.00001\" I=\"1\" />\r\n"
            + "  <DLV A=\"0043\" B=\"\" C=\"DET1\" />\r\n"
            + "  <DLV A=\"DFFF\" B=\"\" C=\"DET-2\" D=\"61184\" E=\"0\" F=\"15\" />\r\n"
            + "</TIM>",
            Encoding.UTF8.GetString(stream.ToArray()));
    }

    [Fact]
    public async Task A_header_reads_back_as_it_was_created()
    {
        var (set, task) = NewSet();
        var layout = new TimeLogPositionLayout
        {
            Latitude = TimeLogField.Fixed(47.12345678951),
            Longitude = TimeLogField.Logged,
            Altitude = TimeLogField.Fixed(432_124L),
            PositionStatus = TimeLogField.Logged,
            Pdop = TimeLogField.Fixed(0.1 + 0.2),
            Satellites = TimeLogField.Fixed((byte)9),
            GpsUtcTime = TimeLogField.Fixed(TimeSpan.FromMilliseconds(1234)),
            GpsUtcDate = TimeLogField.Fixed(new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc)),
        };
        var header = new TimeLogHeader([Definition(0x0001, 3)], layout);
        await using (var log = set.CreateTimeLog(task, header))
        {
            _ = await log.CommitAsync(Ct);
        }

        await using var reader = await set.OpenTimeLogAsync(task.TimeLogs[0], Ct);
        var read = reader.Header.Position;

        Assert.Empty(reader.Diagnostics);
        var shown = header.Position;
        Assert.Equal(TimeLogField.Fixed(47.123456790), shown.Latitude);
        Assert.Equal(TimeLogField.Fixed(432_124L), shown.Altitude);
        Assert.Equal(TimeLogField.Fixed(0.3), shown.Pdop);
        Assert.Equal(TimeLogField.Fixed(TimeSpan.FromMilliseconds(1234)), shown.GpsUtcTime);
        Assert.Equal(TimeLogField.Fixed(47.12345678951), layout.Latitude);
        Assert.Equal(shown.Latitude, read.Latitude);
        Assert.Equal(shown.Longitude, read.Longitude);
        Assert.Equal(shown.Altitude, read.Altitude);
        Assert.Equal(shown.PositionStatus, read.PositionStatus);
        Assert.Equal(shown.Pdop, read.Pdop);
        Assert.Equal(shown.Satellites, read.Satellites);
        Assert.Equal(shown.GpsUtcTime, read.GpsUtcTime);
        Assert.Equal(shown.GpsUtcDate, read.GpsUtcDate);
        Assert.Equal(DateTimeKind.Utc, read.GpsUtcDate.FixedValue!.Value.Kind);
        Assert.Equal("DLV 0: DDI 0001 (DET3)", Assert.Single(reader.Header.ValueDefinitions).ToString());
    }

    [Fact]
    public void A_position_needs_the_fields_the_schema_requires()
    {
        _ = Assert.Throws<ArgumentException>(() => new TimeLogHeader([], new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged }));
        _ = Assert.Throws<ArgumentException>(() => new TimeLogHeader([], new TimeLogPositionLayout { Pdop = TimeLogField.Logged }));

        Assert.True(new TimeLogHeader([]).Position.IsEmpty);
        Assert.Equal(default, (TimeLogField<double>)TimeLogField.Absent);
        Assert.Equal(TimeLogFieldState.Logged, ((TimeLogField<byte>)TimeLogField.Logged).State);
        Assert.Null(((TimeLogField<byte>)TimeLogField.Logged).FixedValue);
        Assert.Equal("Fixed(4)", TimeLogField.Fixed((byte)4).ToString());
        Assert.Equal("LF-F-----", TimeLogTests.Shape(new TimeLogHeader(
            [], new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Fixed(1.0), PositionStatus = TimeLogField.Fixed(IsoPositionStatus.GnssFix) }).Position));
    }

    [Theory]
    [InlineData("latitude")]
    [InlineData("longitude")]
    [InlineData("status")]
    [InlineData("PDOP")]
    [InlineData("HDOP")]
    [InlineData("satellites")]
    [InlineData("GPS time")]
    [InlineData("GPS time fraction")]
    [InlineData("GPS date")]
    [InlineData("longitude range")]
    [InlineData("GPS date before 1980")]
    [InlineData("GPS date after 65534 days")]
    [InlineData("GPS date with time")]
    public void Fixed_values_must_be_in_the_schema_range(string field)
    {
        var valid = new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Logged };
        var layout = field switch
        {
            "latitude" => new TimeLogPositionLayout { Latitude = TimeLogField.Fixed(90.000001), Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Logged },
            "longitude" => new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Fixed(double.NaN), PositionStatus = TimeLogField.Logged },
            "longitude range" => new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Fixed(180.1), PositionStatus = TimeLogField.Logged },
            "GPS date before 1980" => With(valid, date: TimeLogField.Fixed(new DateTime(1979, 12, 31, 0, 0, 0, DateTimeKind.Utc))),
            "GPS date after 65534 days" => With(valid, date: TimeLogField.Fixed(new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(65_535))),
            "GPS date with time" => With(valid, date: TimeLogField.Fixed(new DateTime(2026, 12, 6, 1, 0, 0, DateTimeKind.Utc))),
            "status" => new TimeLogPositionLayout { Latitude = TimeLogField.Logged, Longitude = TimeLogField.Logged, PositionStatus = TimeLogField.Fixed((IsoPositionStatus)16) },
            "PDOP" => With(valid, pdop: TimeLogField.Fixed(100.0)),
            "HDOP" => With(valid, hdop: TimeLogField.Fixed(-0.1)),
            "satellites" => With(valid, satellites: TimeLogField.Fixed((byte)255)),
            "GPS time" => With(valid, time: TimeLogField.Fixed(TimeSpan.FromMilliseconds(-1))),
            "GPS time fraction" => With(valid, time: TimeLogField.Fixed(TimeSpan.FromTicks(12_349_999))),
            _ => With(valid, date: TimeLogField.Fixed(new DateTime(2026, 12, 6))),
        };

        _ = Assert.Throws<ArgumentException>(() => new TimeLogHeader([], layout));
    }

    [Fact]
    public void Value_definitions_follow_the_schema()
    {
        _ = Assert.Throws<ArgumentException>(() => new TimeLogValueDefinition(new IsoDdi(1), IsoId.Parse("DVC1")));
        _ = Assert.Throws<ArgumentException>(() => new TimeLogValueDefinition(new IsoDdi(1), default));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TimeLogValueDefinition(new IsoDdi(1), IsoId.Parse("DET1")) { Pgn = 262_144 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TimeLogValueDefinition(new IsoDdi(1), IsoId.Parse("DET1")) { PgnStopBit = 64 });

        var definition = Definition(1, 1);
        Assert.Equal(-1, definition.Index);
        Assert.Equal("DLV ?: DDI 0001 (DET1)", definition.ToString());
    }

    [Fact]
    public void A_value_definition_belongs_to_one_header()
    {
        var definition = Definition(1, 1);
        var other = Definition(2, 1);

        _ = Assert.Throws<ArgumentException>(() => new TimeLogHeader([other, definition, definition]));
        Assert.Equal(-1, other.Index);
        var header = new TimeLogHeader([other, definition]);
        Assert.Equal(1, definition.Index);
        _ = Assert.Throws<ArgumentException>(() => new TimeLogHeader([definition]));
        _ = Assert.Throws<ArgumentException>(() => new TimeLogHeader([null!]));
        _ = Assert.Throws<ArgumentException>(() => new TimeLogHeader(Enumerable.Range(0, 256).Select(i => Definition(1, 1))));
        Assert.Same(definition, header.ValueDefinitions[1]);
    }

    [Theory]
    [InlineData("local time")]
    [InlineData("UTC time")]
    [InlineData("before 1980")]
    [InlineData("after 2159")]
    [InlineData("no position")]
    [InlineData("no altitude")]
    [InlineData("latitude")]
    [InlineData("longitude")]
    [InlineData("altitude")]
    [InlineData("no status")]
    [InlineData("status")]
    [InlineData("PDOP")]
    [InlineData("no satellites")]
    [InlineData("satellites")]
    [InlineData("no GPS time")]
    [InlineData("local GPS time")]
    [InlineData("GPS time before 1980")]
    [InlineData("other header")]
    [InlineData("256 values")]
    public async Task Entries_that_cannot_be_stored_are_refused_and_nothing_is_written(string problem)
    {
        var header = new TimeLogHeader([Definition(0x0043, 1)], Gnss);
        using var stream = new MemoryStream();
        await using var writer = new TimeLogWriter(stream, header, leaveOpen: true);
        await writer.WriteAsync(Entry(Day), Ct);
        var length = writer.BytesWritten;
        var entry = Entry(Day.AddSeconds(1));
        switch (problem)
        {
            case "local time": entry.Time = DateTime.SpecifyKind(entry.Time, DateTimeKind.Local); break;
            case "UTC time": entry.Time = DateTime.SpecifyKind(entry.Time, DateTimeKind.Utc); break;
            case "before 1980": entry.Time = new DateTime(1979, 12, 31, 23, 59, 59); break;
            case "after 2159": entry.Time = new DateTime(1980, 1, 1).AddDays(65_536); break;
            case "no position": entry.Position = null; break;
            case "no altitude": entry.Position = new GeoPosition(1, 2); break;
            case "latitude": entry.Position = new GeoPosition(-90.1, 2, 0); break;
            case "longitude": entry.Position = new GeoPosition(1, double.NaN, 0); break;
            case "altitude": entry.Position = new GeoPosition(1, 2, 2_200_000_000); break;
            case "no status": entry.PositionStatus = null; break;
            case "status": entry.PositionStatus = (IsoPositionStatus)16; break;
            case "PDOP": entry.Pdop = 99.95; break;
            case "no satellites": entry.Satellites = null; break;
            case "satellites": entry.Satellites = 255; break;
            case "no GPS time": entry.GpsUtcTime = null; break;
            case "local GPS time": entry.GpsUtcTime = DateTime.SpecifyKind(Day, DateTimeKind.Local); break;
            case "GPS time before 1980": entry.GpsUtcTime = new DateTime(1979, 1, 1, 0, 0, 0, DateTimeKind.Utc); break;
            case "other header": entry.Values.Add(new TimeLogHeader([Definition(0x0043, 1)]).ValueDefinitions[0], 1); break;
            default:
                for (var i = 0; i < 256; i++)
                {
                    entry.Values.Add(header.ValueDefinitions[0], i);
                }

                break;
        }

        _ = await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync(entry, Ct).AsTask());

        Assert.Equal(length, writer.BytesWritten);
        await writer.WriteAsync(Entry(Day.AddSeconds(2)), Ct);
        await writer.FlushAsync(Ct);
        Assert.Equal(2 * length, stream.Length);
    }

    [Fact]
    public async Task Fields_the_header_does_not_log_are_not_written()
    {
        var header = new TimeLogHeader([], new TimeLogPositionLayout
        {
            Latitude = TimeLogField.Logged,
            Longitude = TimeLogField.Logged,
            PositionStatus = TimeLogField.Fixed(IsoPositionStatus.GnssFix),
        });
        using var stream = new MemoryStream();
        await using (var writer = new TimeLogWriter(stream, header, leaveOpen: true))
        {
            await writer.WriteAsync(Entry(Day), Ct);
        }

        Assert.Equal(6 + 4 + 4 + 1, stream.Length);
    }

    [Fact]
    public async Task Positions_and_times_are_stored_at_the_file_resolution()
    {
        var header = new TimeLogHeader([], Gnss);
        var entry = Entry(Day.AddTicks(12_345_678));
        entry.Position = new GeoPosition(47.12345675, -8.12345675, 1);
        entry.Pdop = 1.25;

        var record = Assert.Single(await RoundTripAsync(header, entry));

        Assert.Equal(Day.AddMilliseconds(1234), record.Time);
        Assert.Equal(new GeoPosition(47.1234568, -8.1234568, 1), record.Position);
        Assert.Equal(1.3, record.Pdop);
    }

    [Fact]
    public async Task Logged_altitudes_at_the_limits_of_the_binary_field_are_stored()
    {
        var header = new TimeLogHeader([], Gnss);
        var low = Entry(Day);
        low.Position = new GeoPosition(1, 2, int.MinValue);
        var high = Entry(Day.AddSeconds(1));
        high.Position = new GeoPosition(1, 2, int.MaxValue);

        var records = await RoundTripAsync(header, [low, high]);

        Assert.Equal([int.MinValue, int.MaxValue], records.Select(r => r.Position!.Value.Altitude!.Value));
    }

    [Fact]
    public async Task Records_beyond_the_buffer_are_written_in_order()
    {
        var header = new TimeLogHeader([Definition(0x0043, 1)], Gnss);
        var entries = Enumerable.Range(0, 10_000).Select(i =>
        {
            var entry = Entry(Day.AddMilliseconds(i * 100));
            entry.Values.Add(header.ValueDefinitions[0], i);
            return entry;
        });

        var records = await RoundTripAsync(header, [.. entries]);

        Assert.Equal(Enumerable.Range(0, 10_000), records.Select(r => r.Values[0].Value));
        Assert.All(records, r => Assert.Equal(TimeLogIssue.None, r.Issue));
    }

    [Fact]
    public async Task The_writer_closes_the_stream_unless_asked_to_leave_it_open()
    {
        var header = new TimeLogHeader([]);
        var closed = new MemoryStream();
        var open = new MemoryStream();

        await new TimeLogWriter(closed, header).DisposeAsync();
        var writer = new TimeLogWriter(open, header, leaveOpen: true);
        await writer.DisposeAsync();

        Assert.False(closed.CanWrite);
        Assert.True(open.CanWrite);
        _ = await Assert.ThrowsAsync<ObjectDisposedException>(() => writer.WriteAsync(new TimeLogEntry { Time = Day }, Ct).AsTask());
        _ = Assert.Throws<ArgumentException>(() => new TimeLogWriter(closed, header));
    }

    [Fact]
    public void Fixed_values_at_the_schema_limits_are_accepted()
    {
        var layout = new TimeLogPositionLayout
        {
            Latitude = TimeLogField.Fixed(-90.0),
            Longitude = TimeLogField.Fixed(180.0),
            Altitude = TimeLogField.Fixed(long.MaxValue),
            PositionStatus = TimeLogField.Fixed((IsoPositionStatus)15),
            Pdop = TimeLogField.Fixed(99.9),
            Satellites = TimeLogField.Fixed((byte)254),
            GpsUtcTime = TimeLogField.Fixed(TimeSpan.FromMilliseconds(4_294_967_294)),
            GpsUtcDate = TimeLogField.Fixed(new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(65_534)),
        };

        Assert.Equal("FFFFF-FFF", TimeLogTests.Shape(new TimeLogHeader([], layout).Position));
    }

    [Fact]
    public async Task The_last_moments_of_a_day_stay_on_that_day()
    {
        var header = new TimeLogHeader([], Gnss);
        var lastTick = Day.AddDays(1).AddTicks(-1);
        var lastDay = new DateTime(1980, 1, 1).AddDays(65_536).AddTicks(-1);
        var first = Entry(lastTick);
        var last = Entry(lastDay);
        last.GpsUtcTime = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(65_535).AddTicks(-1);

        // Separate files: readers skip a record more than three days after the one before it.
        var early = Assert.Single(await RoundTripAsync(header, first));
        var late = Assert.Single(await RoundTripAsync(header, last));

        Assert.Equal(Day.AddDays(1).AddMilliseconds(-1), early.Time);
        Assert.Equal(DateTime.SpecifyKind(Day.AddDays(1).AddMilliseconds(-1), DateTimeKind.Utc), early.GpsUtcTime);
        Assert.Equal(new DateTime(2159, 6, 6, 23, 59, 59, 999), late.Time);
        Assert.Equal(new DateTime(2159, 6, 5, 23, 59, 59, 999, DateTimeKind.Utc), late.GpsUtcTime);
    }

    [Theory]
    [InlineData(12 * 60, -1 * 24 * 60)] // a day earlier
    [InlineData(30, -40)] // 40 minutes earlier, but on the day before
    [InlineData(12 * 60, -60 - 1)] // more than an hour earlier, by a minute
    [InlineData(12 * 60, 4 * 24 * 60)] // four days later
    public async Task A_time_readers_would_skip_after_the_previous_one_is_refused(int firstMinute, int minutes)
    {
        var header = new TimeLogHeader([], Gnss);
        using var stream = new MemoryStream();
        await using var writer = new TimeLogWriter(stream, header, leaveOpen: true, bufferSize: 0);
        var first = Day.AddMinutes(firstMinute);
        await writer.WriteAsync(Entry(first), Ct);
        var written = writer.BytesWritten;

        var ex = Assert.Throws<ArgumentException>(() => { _ = writer.WriteAsync(Entry(first.AddMinutes(minutes)), Ct).AsTask(); });

        Assert.Contains("Start a new TimeLog", ex.Message, StringComparison.Ordinal);
        Assert.Equal(written, writer.BytesWritten);

        // The next record still follows the first one.
        await writer.WriteAsync(Entry(first.AddDays(3)), Ct);
        Assert.True(writer.BytesWritten > written);
    }

    [Fact]
    public async Task Times_readers_accept_after_the_previous_one_are_written_and_read_back()
    {
        var first = Day.AddHours(12);
        DateTime[] times = [first, first, first.AddMinutes(-60), first.AddDays(3), first.AddDays(3).AddMinutes(-30), first.AddDays(6)];

        var records = await RoundTripAsync(new TimeLogHeader([], Gnss), [.. times.Select(Entry)]);

        Assert.Equal(times, records.Select(r => r.Time));
    }

    [Fact]
    public async Task An_entry_refused_when_the_buffer_is_full_writes_nothing()
    {
        var header = new TimeLogHeader([], Gnss);
        using var stream = new MemoryStream();
        await using var writer = new TimeLogWriter(stream, header, leaveOpen: true, bufferSize: 0);
        await writer.WriteAsync(Entry(Day), Ct);
        var refused = Entry(Day.AddSeconds(1));
        refused.Position = null;

        _ = Assert.Throws<ArgumentException>(() => { _ = writer.WriteAsync(refused, Ct).AsTask(); });

        Assert.Equal(0, stream.Length);
        await writer.WriteAsync(Entry(Day.AddSeconds(2)), Ct);
        Assert.Equal(writer.BytesWritten / 2, stream.Length);
        await writer.FlushAsync(Ct);
        Assert.Equal(writer.BytesWritten, stream.Length);
    }

    [Fact]
    public async Task Only_the_first_256_definitions_of_a_read_header_can_be_logged()
    {
        var definitions = string.Concat(Enumerable.Repeat("""<DLV A="0001" B="" C="DET1"/>""", 300));
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="X" ManagementSoftwareVersion="1" DataTransferOrigin="2">"""
            + """<TSK A="TSK-1" G="4"><TLG A="TLG00001" C="1"/></TSK></ISO11783_TaskData>"""));
        store.SetFile("TLG00001.XML", Encoding.UTF8.GetBytes($"""<TIM A="" D="4">{definitions}</TIM>"""));
        store.SetFile("TLG00001.BIN", Array.Empty<byte>());
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        await using var reader = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        using var stream = new MemoryStream();
        await using var writer = new TimeLogWriter(stream, reader.Header, leaveOpen: true);
        var entry = new TimeLogEntry { Time = Day };

        entry.Values.Add(reader.Header.ValueDefinitions[255], 1);
        await writer.WriteAsync(entry, Ct);
        entry.Values.Add(reader.Header.ValueDefinitions[256], 2);

        _ = Assert.Throws<ArgumentException>(() => { _ = writer.WriteAsync(entry, Ct).AsTask(); });
        Assert.Equal(6 + 1 + 5, writer.BytesWritten);
    }

    [Theory]
    [InlineData("""<PTN A="" B=""/>""")]
    [InlineData("""<PTN A="" B="" D=""/><DLV A="43" B="" C="DET1"/>""")]
    [InlineData("""<PTN A="" B="" D=""/><DLV A="0043" B="" C="DVC1"/>""")]
    public async Task A_read_header_that_breaks_the_schema_is_not_written(string content)
    {
        var (set, header) = await ReadHeaderAsync($"""<TIM A="" D="4">{content}</TIM>""");
        using var stream = new MemoryStream();

        _ = Assert.Throws<ArgumentException>(() => new TimeLogWriter(stream, header));
        _ = Assert.Throws<ArgumentException>(() => set.CreateTimeLog(set.TaskData.Tasks[0], header));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => header.WriteXmlAsync(stream, Ct));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public async Task A_fixed_position_read_with_more_than_nine_fraction_digits_is_written_rounded()
    {
        var (set, header) = await ReadHeaderAsync("""<TIM A="" D="4"><PTN A="52.123456789512" B="-7.0000000004" D=""/></TIM>""");

        await using (var log = set.CreateTimeLog(set.TaskData.Tasks[0], header))
        {
            _ = await log.CommitAsync(Ct);
        }

        using var stream = new MemoryStream();
        await header.WriteXmlAsync(stream, Ct);
        Assert.Contains("""<PTN A="52.12345679" B="-7" D="" />""", Encoding.UTF8.GetString(stream.ToArray()), StringComparison.Ordinal);
        Assert.Equal(52.123456789512, header.Position.Latitude.FixedValue);
    }

    [Fact]
    public async Task A_valid_read_header_is_written_as_it_was_read()
    {
        const string Xml = """<TIM A="" D="4"><PTN A="" B="" C="12" D=""/><DLV A="0043" B="" C="DET1" D="61184"/></TIM>""";
        var (set, header) = await ReadHeaderAsync(Xml);

        await using (var log = set.CreateTimeLog(set.TaskData.Tasks[0], header))
        {
            _ = await log.CommitAsync(Ct);
        }

        using var stream = new MemoryStream();
        await header.WriteXmlAsync(stream, Ct);
        Assert.Contains("""<PTN A="" B="" C="12" D="" />""", Encoding.UTF8.GetString(stream.ToArray()), StringComparison.Ordinal);
        Assert.Equal(["TLG00001", "TLG00002"], set.TaskData.Tasks[0].TimeLogs.Select(t => t.FileName));
    }

    [Theory]
    [InlineData(-63.027147479833637, 0.1 + 0.2)]
    [InlineData(89.9999999995, 1e-10)]
    [InlineData(-0.0, 99.9)]
    public async Task Fixed_values_shown_equal_those_read_back(double latitude, double pdop)
    {
        var (set, task) = NewSet();
        var header = new TimeLogHeader([], new TimeLogPositionLayout
        {
            Latitude = TimeLogField.Fixed(latitude),
            Longitude = TimeLogField.Logged,
            PositionStatus = TimeLogField.Logged,
            Pdop = TimeLogField.Fixed(pdop),
        });
        await using (var log = set.CreateTimeLog(task, header))
        {
            _ = await log.CommitAsync(Ct);
        }

        await using var reader = await set.OpenTimeLogAsync(task.TimeLogs[0], Ct);

        Assert.Equal(header.Position.Latitude, reader.Header.Position.Latitude);
        Assert.Equal(header.Position.Pdop, reader.Header.Position.Pdop);
    }

    [Fact]
    public async Task A_cancelled_commit_can_be_retried()
    {
        var (set, task) = NewSet();
        await using var log = set.CreateTimeLog(task, new TimeLogHeader([], Gnss));
        await log.WriteAsync(Entry(Day), Ct);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => log.CommitAsync(new CancellationToken(canceled: true)));
        Assert.Empty(task.TimeLogs);

        Assert.Equal((uint?)log.BytesWritten, (await log.CommitAsync(Ct)).FileLength);
    }

    [Fact]
    public async Task A_writer_stops_after_a_failed_write_to_the_stream()
    {
        var stream = new FailingStream();
        var writer = new TimeLogWriter(stream, new TimeLogHeader([], Gnss), leaveOpen: true);
        await writer.WriteAsync(Entry(Day), Ct);

        _ = await Assert.ThrowsAsync<IOException>(() => writer.FlushAsync(Ct));

        _ = Assert.Throws<InvalidOperationException>(() => { _ = writer.WriteAsync(Entry(Day), Ct).AsTask(); });
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.FlushAsync(Ct));
        await writer.DisposeAsync();
        Assert.Equal(1, stream.Writes);
    }

    private static async Task<(TaskDataSet Set, TimeLogHeader Header)> ReadHeaderAsync(string xml)
    {
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="X" ManagementSoftwareVersion="1" DataTransferOrigin="2">"""
            + """<TSK A="TSK-1" G="4"><TLG A="TLG00001" C="1"/></TSK></ISO11783_TaskData>"""));
        store.SetFile("TLG00001.XML", Encoding.UTF8.GetBytes(xml));
        store.SetFile("TLG00001.BIN", Array.Empty<byte>());
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        await using var reader = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        return (set, reader.Header);
    }

    private static TimeLogPositionLayout With(
        TimeLogPositionLayout layout,
        TimeLogField<long> altitude = default,
        TimeLogField<double> pdop = default,
        TimeLogField<double> hdop = default,
        TimeLogField<byte> satellites = default,
        TimeLogField<TimeSpan> time = default,
        TimeLogField<DateTime> date = default) => new()
        {
            Latitude = layout.Latitude,
            Longitude = layout.Longitude,
            PositionStatus = layout.PositionStatus,
            Altitude = altitude,
            Pdop = pdop,
            Hdop = hdop,
            Satellites = satellites,
            GpsUtcTime = time,
            GpsUtcDate = date,
        };

    /// <summary>A stream that writes part of the data and then fails, as a full disk can.</summary>
    private sealed class FailingStream : MemoryStream
    {
        public int Writes { get; private set; }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            Writes++;
            Write(buffer, offset, count / 2);
            throw new IOException("The disk is full.");
        }

#if NET
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Writes++;
            Write(buffer.Span[..(buffer.Length / 2)]);
            throw new IOException("The disk is full.");
        }
#endif
    }

    private static TimeLogValueDefinition Definition(int ddi, int deviceElement) =>
        new(new IsoDdi((ushort)ddi), new IsoId("DET", deviceElement));

    private static TimeLogEntry Entry(DateTime time) => new()
    {
        Time = time,
        Position = new GeoPosition(47.5, 8.5, 400_000),
        PositionStatus = IsoPositionStatus.GnssFix,
        Pdop = 1.5,
        Satellites = 9,
        GpsUtcTime = DateTime.SpecifyKind(time, DateTimeKind.Utc),
    };

    private static (TaskDataSet Set, IsoTask Task) NewSet()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Mics);
        set.TaskData.ManagementSoftwareManufacturer = "Test";
        set.TaskData.ManagementSoftwareVersion = "1";
        var task = new IsoTask { Id = IsoId.Parse("TSK-1"), Status = IsoTaskStatus.Completed };
        set.TaskData.Tasks.Add(task);
        return (set, task);
    }

    /// <summary>Writes the entries with a stream writer and reads them back from a set.</summary>
    private static async Task<List<TimeLogRecord>> RoundTripAsync(TimeLogHeader header, params TimeLogEntry[] entries)
    {
        using var binary = new MemoryStream();
        await using (var writer = new TimeLogWriter(binary, header, leaveOpen: true))
        {
            foreach (var entry in entries)
            {
                await writer.WriteAsync(entry, Ct);
            }

            await writer.FlushAsync(Ct);
            Assert.Equal(writer.BytesWritten, binary.Length);
        }

        using var xml = new MemoryStream();
        await header.WriteXmlAsync(xml, Ct);
        var store = new MemoryTaskDataStore();
        store.SetFile("TASKDATA.XML", Encoding.UTF8.GetBytes(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="X" ManagementSoftwareVersion="1" DataTransferOrigin="2">"""
            + """<TSK A="TSK-1" G="4"><TLG A="TLG00001" C="1"/></TSK></ISO11783_TaskData>"""));
        store.SetFile("TLG00001.XML", xml.ToArray());
        store.SetFile("TLG00001.BIN", binary.ToArray());
        var set = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;
        await using var reader = await set.OpenTimeLogAsync(set.TaskData.Tasks[0].TimeLogs[0], Ct);
        Assert.Empty(reader.Diagnostics);
        return await ReadAsync(reader);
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
}
