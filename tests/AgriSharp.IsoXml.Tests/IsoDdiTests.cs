using System;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Data dictionary identifiers.</summary>
public sealed class IsoDdiTests
{
    [Theory]
    [InlineData("0043", 0x0043)]
    [InlineData("dfff", 0xDFFF)]
    [InlineData("FFFF", 0xFFFF)]
    public void A_ddi_is_four_hexadecimal_digits(string text, int value)
    {
        Assert.True(IsoDdi.TryParse(text, out var ddi));
        Assert.Equal(new IsoDdi((ushort)value), ddi);
        Assert.Equal(text.ToUpperInvariant(), ddi.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("43")]
    [InlineData("00043")]
    [InlineData("0x43")]
    [InlineData(" 043")]
    [InlineData("004G")]
    public void Other_text_is_not_a_ddi(string? text)
    {
        Assert.False(IsoDdi.TryParse(text, out _));
        _ = Assert.Throws<FormatException>(() => IsoDdi.Parse(text ?? "x"));
    }

    [Fact]
    public void Ddis_order_by_number()
    {
        var small = new IsoDdi(0x0043);
        var large = new IsoDdi(0x0074);

        Assert.True(small < large);
        Assert.True(large >= small);
        Assert.True(small != large);
        Assert.True(small.CompareTo(large) < 0);
    }
}
