using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A data dictionary identifier (DDI): the number of an entry of the ISO 11783-11 data dictionary, such as
/// <c>0043</c>. ISOXML writes it as two bytes in hexadecimal, i.e. four hexadecimal digits.
/// </summary>
public readonly struct IsoDdi : IEquatable<IsoDdi>, IComparable<IsoDdi>
{
    /// <summary>Creates a DDI from its number.</summary>
    /// <param name="value">The number, e.g. <c>0x0043</c>.</param>
    public IsoDdi(ushort value)
    {
        Value = value;
    }

    /// <summary>The number of the DDI.</summary>
    public ushort Value { get; }

    /// <summary>
    /// Whether the DDI is in the range manufacturers define themselves, <c>E000</c> to <c>FFFE</c> (the data
    /// dictionary's entry "Proprietary DDI Range"). Its meaning depends on the device's manufacturer.
    /// </summary>
    public bool IsProprietary => Value is >= 0xE000 and <= 0xFFFE;

    /// <summary>Whether the DDI is <c>FFFF</c>, which the data dictionary lists as reserved.</summary>
    public bool IsReserved => Value == 0xFFFF;

    /// <summary>Parses a DDI written as four hexadecimal digits, such as <c>0043</c>.</summary>
    /// <exception cref="FormatException"><paramref name="text"/> is not four hexadecimal digits.</exception>
    public static IsoDdi Parse(string text)
    {
        return TryParse(text, out var ddi) ? ddi : throw new FormatException($"'{text}' is not a DDI (four hexadecimal digits).");
    }

    /// <summary>Tries to parse a DDI written as four hexadecimal digits, such as <c>0043</c>.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out IsoDdi ddi)
    {
        // XSD: xs:hexBinary of length 2, which allows upper- and lower-case digits.
        ddi = default;
        if (text is not { Length: 4 })
        {
            return false;
        }

        foreach (var c in text)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'A' and <= 'F') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        ddi = new IsoDdi(ushort.Parse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>Returns the DDI as ISOXML writes it: four upper-case hexadecimal digits, e.g. <c>0043</c>.</summary>
    public override string ToString() => Value.ToString("X4", CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    public bool Equals(IsoDdi other) => Value == other.Value;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is IsoDdi other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Value;

    /// <summary>Orders DDIs by number.</summary>
    public int CompareTo(IsoDdi other) => Value.CompareTo(other.Value);

    /// <summary>Compares two DDIs for equality.</summary>
    public static bool operator ==(IsoDdi left, IsoDdi right) => left.Equals(right);

    /// <summary>Compares two DDIs for inequality.</summary>
    public static bool operator !=(IsoDdi left, IsoDdi right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="left"/> has a smaller number than <paramref name="right"/>.</summary>
    public static bool operator <(IsoDdi left, IsoDdi right) => left.Value < right.Value;

    /// <summary>Returns whether <paramref name="left"/> has a smaller or equal number than <paramref name="right"/>.</summary>
    public static bool operator <=(IsoDdi left, IsoDdi right) => left.Value <= right.Value;

    /// <summary>Returns whether <paramref name="left"/> has a greater number than <paramref name="right"/>.</summary>
    public static bool operator >(IsoDdi left, IsoDdi right) => left.Value > right.Value;

    /// <summary>Returns whether <paramref name="left"/> has a greater or equal number than <paramref name="right"/>.</summary>
    public static bool operator >=(IsoDdi left, IsoDdi right) => left.Value >= right.Value;
}
