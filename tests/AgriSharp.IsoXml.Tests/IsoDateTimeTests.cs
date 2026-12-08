using System;
#if NET
using System.Linq;
#endif
using AgriSharp.IsoXml.Model;
#if NET
using AgriSharp.IsoXml.Serialization;
#endif

namespace AgriSharp.IsoXml.Tests;

/// <summary>Dates and times with an optional offset from UTC.</summary>
public sealed class IsoDateTimeTests
{
    private static readonly DateTime Time = new(2026, 12, 5, 8, 30, 0);

    [Fact]
    public void An_unspecified_time_has_no_offset_unless_given()
    {
        Assert.Null(new IsoDateTime(Time).Offset);
        Assert.Equal(TimeSpan.FromHours(1), new IsoDateTime(Time, TimeSpan.FromHours(1)).Offset);
    }

    [Fact]
    public void A_utc_time_has_the_offset_zero()
    {
        var utc = DateTime.SpecifyKind(Time, DateTimeKind.Utc);

        var value = new IsoDateTime(utc);

        Assert.Equal(TimeSpan.Zero, value.Offset);
        Assert.Equal(DateTimeKind.Unspecified, value.Value.Kind);
        Assert.Equal(value, new IsoDateTime(utc, TimeSpan.Zero));
        Assert.Equal("2026-12-05T08:30:00Z", value.ToString());
        _ = Assert.Throws<ArgumentException>(() => new IsoDateTime(utc, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void A_local_time_needs_an_offset()
    {
        var local = DateTime.SpecifyKind(Time, DateTimeKind.Local);

        _ = Assert.Throws<ArgumentException>(() => new IsoDateTime(local));
        Assert.Equal(TimeSpan.FromHours(-5), new IsoDateTime(local, TimeSpan.FromHours(-5)).Offset);
    }

    [Theory]
    [InlineData(0, 0, 30)]
    [InlineData(14, 1, 0)]
    [InlineData(-14, -1, 0)]
    public void An_offset_is_whole_minutes_within_14_hours(int hours, int minutes, int seconds)
    {
        var offset = new TimeSpan(hours, minutes, seconds);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new IsoDateTime(Time, offset));
    }

    [Fact]
    public void The_extreme_offsets_are_valid()
    {
        Assert.Equal("2026-12-05T08:30:00+14:00", new IsoDateTime(Time, TimeSpan.FromHours(14)).ToString());
        Assert.Equal("2026-12-05T08:30:00-14:00", new IsoDateTime(Time, TimeSpan.FromHours(-14)).ToString());
    }

    [Theory]
    [InlineData("2026-12-05T08:30:00", "2026-12-05T08:30:00", null)]
    [InlineData("2026-12-05T08:30:00Z", "2026-12-05T08:30:00", 0)]
    [InlineData("2026-12-05T08:30:00+01:00", "2026-12-05T08:30:00", 60)]
    [InlineData("2026-12-05T08:30:00-14:00", "2026-12-05T08:30:00", -840)]
    [InlineData("2026-12-05T08:30:00.1234567", "2026-12-05T08:30:00.1234567", null)]
    [InlineData("2026-12-05T08:30:00.5000000000Z", "2026-12-05T08:30:00.5", 0)]
    [InlineData("2024-02-29T23:59:59", "2024-02-29T23:59:59", null)]
    public void An_xml_date_and_time_is_read(string text, string value, int? offsetMinutes)
    {
        var parsed = IsoDateTime.Parse(text);

        Assert.True(IsoDateTime.TryParse(text, out var tried));
        Assert.Equal(parsed, tried);
        Assert.Equal(DateTime.Parse(value, System.Globalization.CultureInfo.InvariantCulture), parsed.Value);
        Assert.Equal(offsetMinutes is { } m ? TimeSpan.FromMinutes(m) : null, parsed.Offset);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-12-05")]
    [InlineData("2026-12-05T08:30")]
    [InlineData("2026-12-05 08:30:00")]
    [InlineData("2026-12-05t08:30:00")]
    [InlineData("2026-12-05T08:30:00z")]
    [InlineData(" 2026-12-05T08:30:00")]
    [InlineData("2026-12-05T08:30:00\n")]
    [InlineData("2026-12-05T08:30:00.")]
    [InlineData("2026-12-05T08:30:00.12345678")]
    [InlineData("2026-12-05T24:00:00")]
    [InlineData("2026-12-05T08:60:00")]
    [InlineData("2026-12-05T08:30:60")]
    [InlineData("2026-02-29T08:30:00")]
    [InlineData("2026-13-01T08:30:00")]
    [InlineData("0000-01-01T00:00:00")]
    [InlineData("-2026-12-05T08:30:00")]
    [InlineData("12026-12-05T08:30:00")]
    [InlineData("2026-12-05T08:30:00+14:01")]
    [InlineData("2026-12-05T08:30:00+01:60")]
    [InlineData("2026-12-05T08:30:00+0100")]
    [InlineData("2026-12-05T08:30:00\u0661")]
    public void Other_text_is_not_a_date_and_time(string text)
    {
        text = System.Text.RegularExpressions.Regex.Unescape(text);

        Assert.False(IsoDateTime.TryParse(text, out var value));
        Assert.Equal(default, value);
        _ = Assert.Throws<FormatException>(() => IsoDateTime.Parse(text));
    }

    [Fact]
    public void Parsing_null_throws_and_trying_gives_false()
    {
        Assert.False(IsoDateTime.TryParse(null, out _));
        _ = Assert.Throws<ArgumentNullException>(() => IsoDateTime.Parse(null!));
    }

    [Theory]
    [InlineData("2026-12-05T08:30:00+00:00")]
    [InlineData("2026-12-05T08:30:00-00:00")]
    public void A_zero_offset_formats_as_utc(string text)
    {
        Assert.Equal("2026-12-05T08:30:00Z", IsoDateTime.Parse(text).ToString());
    }

    [Fact]
    public void A_parsed_value_formats_as_it_was_read()
    {
        foreach (var text in new[] { "2026-12-05T08:30:00", "2026-12-05T08:30:00.25Z", "2026-12-05T08:30:00-03:30" })
        {
            Assert.Equal(text, IsoDateTime.Parse(text).ToString());
        }
    }

#if NET
    [Fact]
    public void The_documented_ordering_skips_missing_and_unreadable_times()
    {
        var task = TaskDataXml.Read(
            """<ISO11783_TaskData VersionMajor="4" VersionMinor="3" ManagementSoftwareManufacturer="FMIS" ManagementSoftwareVersion="1.0" DataTransferOrigin="1">"""
            + """<TSK A="TSK1" G="1"><TIM D="4"/><TIM A="2026-12-05T09:00:00" D="4"/><TIM A="yesterday" D="4"/><TIM A="2026-12-05T08:30:00Z" D="4"/></TSK></ISO11783_TaskData>""")
            .Root.Tasks[0];

        // As getting-started.md shows it.
        var assumed = TimeSpan.FromHours(1);
        var first = task.Times.Where(t => t.Start != default).MinBy(t => t.Start.ToDateTimeOffset(assumed));

        Assert.Same(task.Times[1], first);
        Assert.Throws<ArgumentOutOfRangeException>(() => task.Times.MinBy(t => t.Start.ToDateTimeOffset(assumed)));
    }
#endif
}
