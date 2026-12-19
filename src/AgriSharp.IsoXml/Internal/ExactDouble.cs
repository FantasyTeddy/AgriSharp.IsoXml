#if !NETCOREAPP3_0_OR_GREATER
using System;
using System.Globalization;
using System.Numerics;

namespace AgriSharp.IsoXml.Internal;

/// <summary>
/// Whether a text reads back as a double in a reader that parses exactly, decided without parsing it as a double:
/// .NET Framework parses some texts one unit in the last place off.
/// </summary>
internal static class ExactDouble
{
    /// <summary>
    /// Whether <paramref name="value"/> is the double nearest <paramref name="text"/>, a finite number as "G" formats
    /// it: the text lies closer to the value than half the distance to either neighbour. A text exactly halfway is not
    /// taken, as readers may resolve it either way.
    /// </summary>
    public static bool IsNearest(string text, double value)
    {
        var (number, scale) = Rational(text);
        var (valueNumber, valueScale) = Exact(value);
        foreach (var neighbour in new[] { Step(value, -1), Step(value, 1) })
        {
            if (double.IsInfinity(neighbour))
            {
                continue;
            }

            var (neighbourNumber, neighbourScale) = Exact(neighbour);
            var difference = BigInteger.Abs((number * valueScale) - (valueNumber * scale)) * neighbourScale * 2;
            var gap = BigInteger.Abs((neighbourNumber * valueScale) - (valueNumber * neighbourScale)) * scale;
            if (difference >= gap)
            {
                return false;
            }
        }

        return true;
    }

    // The next double away from zero (by 1) or towards it (by -1); for zero, the smallest of the sign's direction.
    private static double Step(double value, int by)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        return value == 0
            ? BitConverter.Int64BitsToDouble(1) * by
            : BitConverter.Int64BitsToDouble(bits + by);
    }

    // The text as number / scale, from digits, an optional point and an optional exponent.
    private static (BigInteger Number, BigInteger Scale) Rational(string text)
    {
        var e = text.IndexOfAny(['E', 'e']);
        var exponent = e < 0
            ? 0
            : int.Parse(text.Substring(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var mantissa = e < 0 ? text : text.Substring(0, e);
        var parts = mantissa.Split('.');
        var fraction = parts.Length == 2 ? parts[1] : string.Empty;
        var digits = BigInteger.Parse(parts[0] + fraction, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var power = exponent - fraction.Length;
        return power >= 0 ? (digits * BigInteger.Pow(10, power), BigInteger.One) : (digits, BigInteger.Pow(10, -power));
    }

    // The double's exact value as number / scale.
    private static (BigInteger Number, BigInteger Scale) Exact(double value)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var mantissa = bits & 0xF_FFFF_FFFF_FFFF;
        mantissa = exponent == 0 ? mantissa : mantissa | (1L << 52);
        exponent = (exponent == 0 ? 1 : exponent) - 1075;
        var number = new BigInteger(mantissa) * (bits < 0 ? -1 : 1);
        return exponent >= 0
            ? (number * BigInteger.Pow(2, exponent), BigInteger.One)
            : (number, BigInteger.Pow(2, -exponent));
    }
}
#endif
