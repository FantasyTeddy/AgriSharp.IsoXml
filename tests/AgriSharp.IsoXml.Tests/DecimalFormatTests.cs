using System;
using System.Globalization;
using System.Numerics;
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
    [InlineData(4618374110623270304L)]   // 5.94021915734757 reads back as this value on .NET Framework only
    [InlineData(4591870180066957722L)]   // 0.1
    [InlineData(4546256821246921765L)]   // a 10 m cell in degrees north
    public void A_double_attribute_reads_back_in_a_reader_that_parses_exactly(long bits)
    {
        var value = BitConverter.Int64BitsToDouble(bits);
        var text = ValueFormat.Format(value, ValueFormat.Shortest);

        Assert.True(IsNearest(text, value), text);
    }

    [Fact]
    public void Random_double_attributes_read_back_in_a_reader_that_parses_exactly()
    {
        var random = new Random(3);
        for (var i = 0; i < 20_000; i++)
        {
            var value = (random.NextDouble() * 200) - 100;
            Assert.True(IsNearest(ValueFormat.Format(value, ValueFormat.Shortest), value));
        }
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

    // Whether value is the double nearest the decimal text, computed exactly: the text is closer to value than half
    // the distance to either neighbour of value.
    private static bool IsNearest(string text, double value)
    {
        var (number, scale) = Rational(text);
        var (vn, vd) = Exact(value);
        foreach (var neighbour in new[] { Step(value, -1), Step(value, 1) })
        {
            var (nn, nd) = Exact(neighbour);
            var difference = BigInteger.Abs((number * vd) - (vn * scale)) * nd * 2;
            var gap = BigInteger.Abs((nn * vd) - (vn * nd)) * scale;
            if (difference >= gap)
            {
                return false;
            }
        }

        return true;

        static double Step(double v, int by) =>
            BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v) + (v >= 0 ? by : -by));

        static (BigInteger Number, BigInteger Scale) Rational(string s)
        {
            var parts = s.Split('.');
            var fraction = parts.Length == 2 ? parts[1] : "";
            return (BigInteger.Parse(parts[0] + fraction, CultureInfo.InvariantCulture), BigInteger.Pow(10, fraction.Length));
        }

        static (BigInteger Number, BigInteger Denominator) Exact(double v)
        {
            var bits = BitConverter.DoubleToInt64Bits(v);
            var exponent = (int)((bits >> 52) & 0x7FF);
            var mantissa = bits & 0xF_FFFF_FFFF_FFFF;
            mantissa = exponent == 0 ? mantissa : mantissa | (1L << 52);
            exponent = (exponent == 0 ? 1 : exponent) - 1075;
            var number = new BigInteger(mantissa) * (bits < 0 ? -1 : 1);
            return exponent >= 0 ? (number * BigInteger.Pow(2, exponent), 1) : (number, BigInteger.Pow(2, -exponent));
        }
    }
}
