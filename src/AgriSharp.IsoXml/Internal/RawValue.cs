using System;

namespace AgriSharp.IsoXml.Internal;

/// <summary>From a presented or physical value back to a raw value, for value presentations and the dictionary.</summary>
internal static class RawValue
{
    // Below this distance from a half, double arithmetic, or the difference between a double and its 15 digits, may
    // have moved the quotient across it, so it is decided on the values as written. For any quotient within the range
    // of int that difference stays below about 5e-5. The decimal decision holds for scales from about 1e-13 up and
    // values up to about 7.9e28, which covers the schema's scales (1e-9 to 1e8).
    private const double HalfWindow = 1e-4;

    /// <summary>
    /// value / divisor − offset to the nearest whole number, an exact half away from zero, with the value and divisor
    /// taken to 15 significant digits (<see cref="DecimalOf.Double"/>), so that 1.005 / 0.01 is the half 100.5;
    /// <see langword="null"/> if a value is not finite, the divisor is not positive, or the result is outside
    /// <see cref="int"/>.
    /// </summary>
    public static int? Nearest(double value, double divisor, int offset)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || !(divisor > 0) || double.IsInfinity(divisor))
        {
            return null;
        }

        var quotient = (value / divisor) - offset;
        if (double.IsNaN(quotient) || Math.Abs(quotient) > (double)int.MaxValue + 2)
        {
            return null;
        }

        var fraction = Math.Abs(quotient - Math.Truncate(quotient));
        var rounded = Math.Abs(fraction - 0.5) > HalfWindow
            ? Math.Round(quotient)
            : NearHalf(value, divisor, offset);
        return rounded is { } raw && raw >= int.MinValue && raw <= int.MaxValue ? (int)raw : null;
    }

    private static double? NearHalf(double value, double divisor, int offset)
    {
        try
        {
            var d = DecimalOf.Double(divisor);
            return d == 0
                ? null
                : (double)Math.Round((DecimalOf.Double(value) / d) - offset, MidpointRounding.AwayFromZero);
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}
