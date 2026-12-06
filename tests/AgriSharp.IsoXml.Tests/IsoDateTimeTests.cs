using System;
using AgriSharp.IsoXml.Model;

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
}
