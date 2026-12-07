using System;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// Decimals as written, with 15 significant digits on every runtime. Since .NET 11 a cast from double to decimal
/// gives the double's exact binary value (0.1 gives 0.1000000000000000055511151231); .NET 10 and earlier, and
/// .NET Framework, round it to about 15 digits.
/// </summary>
public sealed class DecimalFormatTests
{
    private static readonly int[] PlainZero = [0, 0, 0, 0];

    [Theory]
    [InlineData(0.0001, "0.0001")]
    [InlineData(0.1, "0.1")]
    [InlineData(0.3, "0.3")]
    [InlineData(123456.789, "123456.789")]
    [InlineData(2.5e-7, "0.00000025")]
    [InlineData(-0.1, "-0.1")]
    [InlineData(0.1 + 0.2, "0.3")]
    // Rounded to nearest at the 15th digit; the cast of .NET 10 gave 93051.9944955836.
    [InlineData(93051.99449558365, "93051.9944955837")]
    public void A_decimal_attribute_is_written_with_15_significant_digits(double value, string expected)
    {
        Assert.Equal(expected, ValueFormat.Format(value, 28));
    }

    [Theory]
    [InlineData(7e27, "7000000000000000000000000000")]
    public void A_large_decimal_attribute_has_no_binary_digits(double value, string expected)
    {
        Assert.Equal(expected, ValueFormat.Format(value, 0));
    }

    [Fact]
    public void Fraction_digits_are_rounded_from_the_15_digit_value()
    {
        // The binary value is 0.12344999…; its 15 digits 0.12345 round up.
        Assert.Equal("0.1235", ValueFormat.Format(0.12345, 4));
    }

    [Theory]
    [InlineData(0.0001, 4, true)]
    [InlineData(47.123456789, 9, true)]
    [InlineData(-8.987654321, 9, true)]
    [InlineData(47.1234567891, 9, false)]
    // 15 digits: 48.8887419639999; the cast of .NET 10 gave 48.888741964.
    [InlineData(48.88874196399995, 9, false)]
    public void Fraction_digits_are_counted_on_the_written_text(double value, int fractionDigits, bool expected)
    {
        Assert.Equal(expected, TimeLogFormat.HasFractionDigits(value, fractionDigits));
    }

    [Theory]
    [InlineData(47.123456789, 9, "47.123456789")]
    [InlineData(0.1, 28, "0.1")]
    [InlineData(1.5, 28, "1.5")]
    [InlineData(93051.99449558365, 28, "93051.9944955837")]
    [InlineData(47.1000000000001, 9, "47.1")]
    [InlineData(1e-12, 9, "0")]
    [InlineData(1e-30, 28, "0")]
    public void A_header_decimal_is_written_without_binary_digits_or_trailing_zeros(double value, int fractionDigits, string expected)
    {
        Assert.Equal(expected, TimeLogFormat.DecimalText(value, fractionDigits));
    }

    [Theory]
    [InlineData(-0.0)]
    [InlineData(-1e-30)]
    public void Zero_has_no_sign(double value)
    {
        Assert.Equal(PlainZero, decimal.GetBits(DecimalOf.Double(value)));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(1e30)]
    public void A_value_without_a_decimal_overflows(double value)
    {
        Assert.Throws<OverflowException>(() => DecimalOf.Double(value));
    }
}
