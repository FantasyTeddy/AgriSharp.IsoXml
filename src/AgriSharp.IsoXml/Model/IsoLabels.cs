using System;
using System.Diagnostics.CodeAnalysis;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// The structure label of a device description (<c>DVC.F</c> <c>DeviceStructureLabel</c>): 7 to 39 bytes, written in
/// hexadecimal. Nothing in it is decoded.
/// </summary>
/// <remarks>
/// The schema (official) allows 7 to 39 bytes in version 4 and exactly 7 in version 3, and none of the first seven bytes
/// may be <c>FF</c>. The default value has no bytes and is not a valid label.
/// </remarks>
public readonly struct IsoStructureLabel : IEquatable<IsoStructureLabel>
{
    private readonly byte[]? _bytes;

    /// <summary>Creates a label from its bytes, which are copied.</summary>
    /// <exception cref="ArgumentException">The bytes do not form a label as the schema defines it.</exception>
    public IsoStructureLabel(ReadOnlySpan<byte> bytes)
    {
        if (!IsValid(bytes))
        {
            throw new ArgumentException("A structure label has 7 to 39 bytes, and none of the first seven is FF.", nameof(bytes));
        }

        _bytes = bytes.ToArray();
    }

    private IsoStructureLabel(byte[] bytes) => _bytes = bytes;

    /// <summary>The number of bytes.</summary>
    public int Length => _bytes?.Length ?? 0;

    /// <summary>The bytes.</summary>
    public ReadOnlySpan<byte> AsSpan() => _bytes;

    /// <summary>A copy of the bytes.</summary>
    public byte[] ToArray() => AsSpan().ToArray();

    /// <summary>Parses a label written in hexadecimal.</summary>
    /// <exception cref="FormatException"><paramref name="text"/> is not a structure label.</exception>
    public static IsoStructureLabel Parse(string text) =>
        TryParse(text, out var label) ? label : throw new FormatException($"'{text}' is not a structure label (7 to 39 bytes in hexadecimal; none of the first seven FF).");

    /// <summary>Tries to parse a label written in hexadecimal, in either case.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out IsoStructureLabel label)
    {
        label = default;
        if (HexBytes.TryDecode(text) is not { } bytes || !IsValid(bytes))
        {
            return false;
        }

        label = new IsoStructureLabel(bytes);
        return true;
    }

    /// <summary>Returns the label as ISOXML writes it: upper-case hexadecimal digits.</summary>
    public override string ToString() => HexBytes.Encode(AsSpan());

    /// <summary>Whether two labels have the same bytes.</summary>
    public bool Equals(IsoStructureLabel other) => AsSpan().SequenceEqual(other.AsSpan());

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is IsoStructureLabel other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HexBytes.Hash(AsSpan());

    /// <summary>Whether two labels have the same bytes.</summary>
    public static bool operator ==(IsoStructureLabel left, IsoStructureLabel right) => left.Equals(right);

    /// <summary>Whether two labels differ.</summary>
    public static bool operator !=(IsoStructureLabel left, IsoStructureLabel right) => !left.Equals(right);

    // Schema: length 7 to 39 (version 4); the pattern excludes FF in each of the first seven bytes.
    private static bool IsValid(ReadOnlySpan<byte> bytes) => bytes.Length is >= 7 and <= 39 && bytes[..7].IndexOf((byte)0xFF) < 0;
}

/// <summary>
/// The localization label of a device description (<c>DVC.G</c> <c>DeviceLocalizationLabel</c>): 7 bytes, written in
/// hexadecimal. Nothing in it is decoded.
/// </summary>
/// <remarks>
/// The schema (official) requires 7 bytes, the first <c>FF</c> and none of the others. The default value has no bytes and
/// is not a valid label.
/// </remarks>
public readonly struct IsoLocalizationLabel : IEquatable<IsoLocalizationLabel>
{
    private readonly byte[]? _bytes;

    /// <summary>Creates a label from its bytes, which are copied.</summary>
    /// <exception cref="ArgumentException">The bytes do not form a label as the schema defines it.</exception>
    public IsoLocalizationLabel(ReadOnlySpan<byte> bytes)
    {
        if (!IsValid(bytes))
        {
            throw new ArgumentException("A localization label has 7 bytes: FF, then six that are not FF.", nameof(bytes));
        }

        _bytes = bytes.ToArray();
    }

    private IsoLocalizationLabel(byte[] bytes) => _bytes = bytes;

    /// <summary>The number of bytes: 7, or 0 for the default value.</summary>
    public int Length => _bytes?.Length ?? 0;

    /// <summary>The bytes.</summary>
    public ReadOnlySpan<byte> AsSpan() => _bytes;

    /// <summary>A copy of the bytes.</summary>
    public byte[] ToArray() => AsSpan().ToArray();

    /// <summary>Parses a label written in hexadecimal.</summary>
    /// <exception cref="FormatException"><paramref name="text"/> is not a localization label.</exception>
    public static IsoLocalizationLabel Parse(string text) =>
        TryParse(text, out var label) ? label : throw new FormatException($"'{text}' is not a localization label (7 bytes in hexadecimal: FF, then six that are not FF).");

    /// <summary>Tries to parse a label written in hexadecimal, in either case.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out IsoLocalizationLabel label)
    {
        label = default;
        if (HexBytes.TryDecode(text) is not { } bytes || !IsValid(bytes))
        {
            return false;
        }

        label = new IsoLocalizationLabel(bytes);
        return true;
    }

    /// <summary>Returns the label as ISOXML writes it: upper-case hexadecimal digits.</summary>
    public override string ToString() => HexBytes.Encode(AsSpan());

    /// <summary>Whether two labels have the same bytes.</summary>
    public bool Equals(IsoLocalizationLabel other) => AsSpan().SequenceEqual(other.AsSpan());

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is IsoLocalizationLabel other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HexBytes.Hash(AsSpan());

    /// <summary>Whether two labels have the same bytes.</summary>
    public static bool operator ==(IsoLocalizationLabel left, IsoLocalizationLabel right) => left.Equals(right);

    /// <summary>Whether two labels differ.</summary>
    public static bool operator !=(IsoLocalizationLabel left, IsoLocalizationLabel right) => !left.Equals(right);

    // Schema: length 7; the pattern requires FF first and excludes FF in the other bytes.
    private static bool IsValid(ReadOnlySpan<byte> bytes) => bytes.Length == 7 && bytes[0] == 0xFF && bytes[1..].IndexOf((byte)0xFF) < 0;
}
