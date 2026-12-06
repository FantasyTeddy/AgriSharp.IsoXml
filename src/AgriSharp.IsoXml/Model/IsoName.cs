using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// The NAME of a control function on the ISOBUS, e.g. a device's <c>DVC.D</c> <c>ClientNAME</c>: eight bytes, written as
/// sixteen hexadecimal digits with the most significant byte first.
/// </summary>
/// <remarks>
/// The schema defines only the size (official). The fields below and their bit positions come from implementations:
/// isoxml-go documents them and ISOv4Plugin decodes them the same way, both citing ISO 11783-5 (with SAE J1939-81),
/// which this library has not checked. From the most significant bit: self-configurable address (1 bit), industry
/// group (3), device class instance (4), device class (7), a reserved bit, function (8), function instance (5), ECU
/// instance (3), manufacturer code (11) and identity number (21).
/// </remarks>
public readonly struct IsoName : IEquatable<IsoName>
{
    /// <summary>Creates a NAME from its 64-bit value.</summary>
    /// <param name="value">The value, most significant byte first as written, e.g. <c>0xA00084000E2A9B12</c>.</param>
    public IsoName(ulong value)
    {
        Value = value;
    }

    /// <summary>The 64-bit value.</summary>
    public ulong Value { get; }

    /// <summary>Whether the control function can choose its own address (the most significant bit).</summary>
    public bool SelfConfigurableAddress => (Value >> 63) != 0;

    /// <summary>The industry group (3 bits); implementations treat 2 as agricultural and forestry equipment.</summary>
    public byte IndustryGroup => (byte)((Value >> 60) & 0x7);

    /// <summary>The instance of the device class (4 bits); isoxml-go calls it vehicle system instance.</summary>
    public byte DeviceClassInstance => (byte)((Value >> 56) & 0xF);

    /// <summary>The device class (7 bits); isoxml-go calls it vehicle system.</summary>
    public byte DeviceClass => (byte)((Value >> 49) & 0x7F);

    /// <summary>The function (8 bits).</summary>
    public byte Function => (byte)((Value >> 40) & 0xFF);

    /// <summary>The instance of the function (5 bits).</summary>
    public byte FunctionInstance => (byte)((Value >> 35) & 0x1F);

    /// <summary>The instance of the ECU (3 bits).</summary>
    public byte EcuInstance => (byte)((Value >> 32) & 0x7);

    /// <summary>The manufacturer code (11 bits).</summary>
    public ushort ManufacturerCode => (ushort)((Value >> 21) & 0x7FF);

    /// <summary>The identity number the manufacturer assigned (21 bits).</summary>
    public uint IdentityNumber => (uint)(Value & 0x1FFFFF);

    /// <summary>Parses a NAME written as sixteen hexadecimal digits.</summary>
    /// <exception cref="FormatException"><paramref name="text"/> is not sixteen hexadecimal digits.</exception>
    public static IsoName Parse(string text) =>
        TryParse(text, out var name) ? name : throw new FormatException($"'{text}' is not a NAME (sixteen hexadecimal digits).");

    /// <summary>Tries to parse a NAME written as sixteen hexadecimal digits, in either case (xs:hexBinary of length 8).</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out IsoName name)
    {
        name = default;
        if (text is not { Length: 16 } || !HexBytes.IsHex(text))
        {
            return false;
        }

        name = new IsoName(ulong.Parse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>Returns the NAME as ISOXML writes it: sixteen upper-case hexadecimal digits.</summary>
    public override string ToString() => Value.ToString("X16", CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    public bool Equals(IsoName other) => Value == other.Value;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is IsoName other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Value.GetHashCode();

    /// <summary>Compares two NAMEs for equality.</summary>
    public static bool operator ==(IsoName left, IsoName right) => left.Equals(right);

    /// <summary>Compares two NAMEs for inequality.</summary>
    public static bool operator !=(IsoName left, IsoName right) => !left.Equals(right);
}
