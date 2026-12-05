using System;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

public class IsoIdTests
{
    [Theory]
    [InlineData("TSK1", "TSK", 1)]
    [InlineData("TSK-12", "TSK", -12)]
    [InlineData("CTR0", "CTR", 0)]
    [InlineData("PFD99999999999", "PFD", 99_999_999_999)]
    [InlineData("PFD-9999999999", "PFD", -9_999_999_999)]
    public void TryParse_accepts_valid_ids(string text, string code, long number)
    {
        Assert.True(IsoId.TryParse(text, out var id));
        Assert.Equal(code, id.TypeCode);
        Assert.Equal(number, id.Number);
        Assert.Equal(text, id.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("TSK")]
    [InlineData("TSK-")]
    [InlineData("tsk1")]
    [InlineData("TS1")]
    [InlineData("TSK 1")]
    [InlineData("TSK+1")]
    [InlineData("TSK1.5")]
    [InlineData("TSK123456789012")]
    public void TryParse_rejects_invalid_ids(string? text)
    {
        Assert.False(IsoId.TryParse(text, out _));
    }

    [Fact]
    public void Leading_zeros_parse_to_the_same_id()
    {
        Assert.Equal(IsoId.Parse("TSK1"), IsoId.Parse("TSK01"));
        Assert.Equal("TSK1", IsoId.Parse("TSK01").ToString());
    }

    [Fact]
    public void Constructor_validates_type_code()
    {
        Assert.Throws<ArgumentException>(() => new IsoId("tsk", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new IsoId("TSK", 100_000_000_000));
    }
}
