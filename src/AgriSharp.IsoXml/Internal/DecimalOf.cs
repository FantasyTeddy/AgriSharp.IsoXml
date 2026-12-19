using System;
using System.Globalization;

namespace AgriSharp.IsoXml.Internal;

/// <summary>Decimals of doubles, rounded to the digits a double holds.</summary>
internal static class DecimalOf
{
    // Dividing by one with 28 zero fraction digits removes a decimal's trailing zeros.
    private const decimal One = 1.0000000000000000000000000000m;

    /// <summary>
    /// The decimal of <paramref name="value"/> rounded to 15 significant digits, the most that every double keeps
    /// through text, without trailing zeros: 0.1 gives 0.1. A cast does not do this on every runtime: before .NET 11
    /// it keeps 15 significant digits but does not always round the last to the nearest, and since .NET 11 it gives the
    /// double's exact binary value (0.1000000000000000055511151231). On .NET Framework, a value exactly halfway
    /// between two 15-digit decimals may round the other way than on .NET Core (in its last digit).
    /// </summary>
    /// <exception cref="OverflowException">The value is not finite, or its 15 digits are beyond the range of a decimal.</exception>
    public static decimal Double(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new OverflowException("A value that is not finite has no decimal.");
        }

        return Normalize(decimal.Parse(value.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    /// <summary>A decimal's trailing zeros removed: 1.500 gives 1.5, and any zero, negative or with fraction digits, gives 0.</summary>
    public static decimal Normalize(decimal value) => value == 0m ? 0m : value / One;
}
