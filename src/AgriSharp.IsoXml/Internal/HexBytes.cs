using System;

namespace AgriSharp.IsoXml.Internal;

/// <summary>Hexadecimal text for <c>xs:hexBinary</c> values, on every target framework.</summary>
internal static class HexBytes
{
    private const string Digits = "0123456789ABCDEF";

    /// <summary>Whether every character is a hexadecimal digit, in either case; true for the empty string.</summary>
    public static bool IsHex(string text)
    {
        foreach (var c in text)
        {
            if (DigitValue(c) < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Decodes an even number of hexadecimal digits, in either case; null if the text is not such.</summary>
    public static byte[]? TryDecode(string? text)
    {
        if (text is null || text.Length % 2 != 0)
        {
            return null;
        }

        var bytes = new byte[text.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            var high = DigitValue(text[2 * i]);
            var low = DigitValue(text[(2 * i) + 1]);
            if (high < 0 || low < 0)
            {
                return null;
            }

            bytes[i] = (byte)((high << 4) | low);
        }

        return bytes;
    }

    /// <summary>Encodes bytes as upper-case hexadecimal digits.</summary>
    public static string Encode(ReadOnlySpan<byte> bytes)
    {
        var chars = new char[bytes.Length * 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            chars[2 * i] = Digits[bytes[i] >> 4];
            chars[(2 * i) + 1] = Digits[bytes[i] & 0xF];
        }

        return new string(chars);
    }

    /// <summary>A hash of the bytes (FNV-1a).</summary>
    public static int Hash(ReadOnlySpan<byte> bytes)
    {
        var hash = 2166136261u;
        foreach (var b in bytes)
        {
            hash = unchecked((hash ^ b) * 16777619u);
        }

        return unchecked((int)hash);
    }

    private static int DigitValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'A' and <= 'F' => c - 'A' + 10,
        >= 'a' and <= 'f' => c - 'a' + 10,
        _ => -1,
    };
}
