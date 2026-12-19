using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// The identifier of an ISOXML element, such as <c>TSK12</c> or <c>TSK-12</c>: a three-letter
/// type code followed by a signed number; a negative number is written with a dash. The library takes negative
/// numbers to mark IDs created by a task controller and positive ones IDs created by a farm management information
/// system; it has not verified this split against the standard.
/// </summary>
public readonly struct IsoId : IEquatable<IsoId>, IComparable<IsoId>
{
    // XSD: minLength 4, maxLength 14, pattern (XXX|XXX-)([0-9])+
    private const int MaxLength = 14;
    internal const long MaxNumber = 99_999_999_999;   // "XXX" + 11 digits
    internal const long MinNumber = -9_999_999_999;   // "XXX-" + 10 digits

    private readonly string? _typeCode;

    /// <summary>Creates an ID from a type code and a number.</summary>
    /// <param name="typeCode">The element code, three upper-case ASCII letters such as <c>TSK</c>.</param>
    /// <param name="number">The number. Negative numbers are written with a dash (<c>TSK-12</c>).</param>
    /// <exception cref="ArgumentException"><paramref name="typeCode"/> is not three upper-case letters.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The formatted ID would exceed 14 characters.</exception>
    public IsoId(string typeCode, long number)
    {
        if (!IsValidTypeCode(typeCode))
        {
            throw new ArgumentException("The type code must consist of three upper-case ASCII letters.", nameof(typeCode));
        }

        if (number is > MaxNumber or < MinNumber)
        {
            throw new ArgumentOutOfRangeException(nameof(number), number, "The formatted ID must not exceed 14 characters.");
        }

        _typeCode = typeCode;
        Number = number;
    }

    /// <summary>The three-letter element code, e.g. <c>TSK</c>.</summary>
    public string TypeCode => _typeCode ?? string.Empty;

    /// <summary>The signed number of the ID.</summary>
    public long Number { get; }

    /// <summary>Parses an ID such as <c>TSK12</c> or <c>TSK-12</c>.</summary>
    /// <exception cref="FormatException"><paramref name="text"/> is not a valid ID.</exception>
    public static IsoId Parse(string text)
    {
        return TryParse(text, out var id) ? id : throw new FormatException($"'{text}' is not a valid ISOXML ID.");
    }

    /// <summary>Tries to parse an ID such as <c>TSK12</c> or <c>TSK-12</c>.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out IsoId id)
    {
        id = default;
        if (text is null || text.Length < 4 || text.Length > MaxLength)
        {
            return false;
        }

        var typeCode = text.Substring(0, 3);
        if (!IsValidTypeCode(typeCode))
        {
            return false;
        }

        var negative = text[3] == '-';
        var digits = text.Substring(negative ? 4 : 3);
        if (digits.Length == 0)
        {
            return false;
        }

        foreach (var c in digits)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        var magnitude = long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        id = new IsoId(typeCode, negative ? -magnitude : magnitude);
        return true;
    }

    /// <summary>Returns the ID in its canonical form, e.g. <c>TSK-12</c>.</summary>
    public override string ToString()
    {
        if (_typeCode is null)
        {
            return string.Empty;
        }

        return Number < 0
            ? _typeCode + "-" + (-Number).ToString(CultureInfo.InvariantCulture)
            : _typeCode + Number.ToString(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public bool Equals(IsoId other) => string.Equals(TypeCode, other.TypeCode, StringComparison.Ordinal) && Number == other.Number;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is IsoId other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => (StringComparer.Ordinal.GetHashCode(TypeCode) * 397) ^ Number.GetHashCode();

    /// <summary>Orders IDs by type code, then by number.</summary>
    public int CompareTo(IsoId other)
    {
        var byCode = string.CompareOrdinal(TypeCode, other.TypeCode);
        return byCode != 0 ? byCode : Number.CompareTo(other.Number);
    }

    /// <summary>Compares two IDs for equality.</summary>
    public static bool operator ==(IsoId left, IsoId right) => left.Equals(right);

    /// <summary>Compares two IDs for inequality.</summary>
    public static bool operator !=(IsoId left, IsoId right) => !left.Equals(right);

    /// <summary>Returns whether <paramref name="left"/> sorts before <paramref name="right"/>.</summary>
    public static bool operator <(IsoId left, IsoId right) => left.CompareTo(right) < 0;

    /// <summary>Returns whether <paramref name="left"/> sorts before or equal to <paramref name="right"/>.</summary>
    public static bool operator <=(IsoId left, IsoId right) => left.CompareTo(right) <= 0;

    /// <summary>Returns whether <paramref name="left"/> sorts after <paramref name="right"/>.</summary>
    public static bool operator >(IsoId left, IsoId right) => left.CompareTo(right) > 0;

    /// <summary>Returns whether <paramref name="left"/> sorts after or equal to <paramref name="right"/>.</summary>
    public static bool operator >=(IsoId left, IsoId right) => left.CompareTo(right) >= 0;

    private static bool IsValidTypeCode(string? code)
    {
        return code is { Length: 3 }
            && code[0] is >= 'A' and <= 'Z'
            && code[1] is >= 'A' and <= 'Z'
            && code[2] is >= 'A' and <= 'Z';
    }
}
