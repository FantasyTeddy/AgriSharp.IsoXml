using System;
using System.IO;
using System.Text;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>A reader for the text of an XML file, and how it was decoded.</summary>
/// <param name="Reader">The text.</param>
/// <param name="NonUtf8EncodingName">The encoding the file is read with, if that is not UTF-8.</param>
/// <param name="InvalidUtf8">Where the file is not valid UTF-8 although it states no encoding or claims UTF-8.</param>
/// <param name="ReadWithFallback">
/// Whether such a file was read with the caller's encoding; otherwise each invalid place was replaced by U+FFFD.
/// </param>
internal readonly record struct DecodedXml(
    TextReader Reader, string? NonUtf8EncodingName, InvalidUtf8? InvalidUtf8 = null, bool ReadWithFallback = false);

/// <summary>The places where a file that should be UTF-8 is not valid UTF-8.</summary>
/// <param name="Count">The number of places.</param>
/// <param name="FirstOffset">The byte offset of the first place in the file.</param>
/// <param name="HasValidMultiByteSequences">
/// Whether the file also contains valid multi-byte UTF-8 sequences, which 8-bit text practically never does:
/// then it is most likely damaged UTF-8 rather than text in another encoding.
/// </param>
internal sealed record InvalidUtf8(int Count, int FirstOffset, bool HasValidMultiByteSequences);

/// <summary>
/// Chooses how the bytes of an XML file are read as text, without building the whole text in memory.
/// The standard requires UTF-8, but files from older software are often in an 8-bit encoding, sometimes with
/// a wrong or missing declaration. The rules: a byte order mark, or else a declared encoding, chooses the
/// encoding. Text marked or declared as UTF-8 (or undeclared) that is not valid UTF-8 is read with the caller's
/// encoding if one is given; otherwise it is read as UTF-8 with each invalid place replaced by U+FFFD, and
/// reported. The encoding is never guessed. Latin-1, Windows-1252 and ISO-8859-15 are decoded here, because
/// .NET does not provide the latter two without an extra encoding provider. Other declared code pages are
/// refused with a clear message, the same on every runtime.
/// </summary>
internal static class XmlTextDecoder
{
    private static readonly char[] Latin1 = BuildTable(null);

    // Windows-1252 differs from Latin-1 only in 0x80..0x9F; unassigned positions map to the C1 control.
    private static readonly char[] Windows1252 = BuildTable(table =>
        "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F\u0090‘’“”•–—˜™š›œ\u009DžŸ"
            .CopyTo(0, table, 0x80, 32));

    // ISO-8859-15 differs from Latin-1 in eight positions, e.g. the euro sign at 0xA4.
    private static readonly char[] Latin9 = BuildTable(table =>
    {
        table[0xA4] = '€';
        table[0xA6] = 'Š';
        table[0xA8] = 'š';
        table[0xB4] = 'Ž';
        table[0xB8] = 'ž';
        table[0xBC] = 'Œ';
        table[0xBD] = 'œ';
        table[0xBE] = 'Ÿ';
    });

    /// <param name="bytes">The content of the file.</param>
    /// <param name="fallback">
    /// The encoding for a file that is not valid UTF-8 although it states no encoding or claims UTF-8, or
    /// <see langword="null"/> to read such a file as UTF-8 with replacement characters.
    /// </param>
    public static DecodedXml Decode(ArraySegment<byte> bytes, Encoding? fallback = null)
    {
        if (StartsWith(bytes, 0xFF, 0xFE, 0, 0) || StartsWith(bytes, 0, 0, 0xFE, 0xFF))
        {
            throw new IsoXmlFormatException("The file is encoded as UTF-32, which is not supported; convert it to UTF-8.");
        }

        if (StartsWith(bytes, 0xEF, 0xBB, 0xBF))
        {
            return Utf8OrFallback(Slice(bytes, 3), fallback, 3);
        }

        if (StartsWith(bytes, 0xFF, 0xFE) || StartsWith(bytes, (byte)'<', 0, (byte)'?', 0))
        {
            return new DecodedXml(Reader(Slice(bytes, StartsWith(bytes, 0xFF, 0xFE) ? 2 : 0), Encoding.Unicode), "UTF-16");
        }

        if (StartsWith(bytes, 0xFE, 0xFF) || StartsWith(bytes, 0, (byte)'<', 0, (byte)'?'))
        {
            return new DecodedXml(Reader(Slice(bytes, StartsWith(bytes, 0xFE, 0xFF) ? 2 : 0), Encoding.BigEndianUnicode), "UTF-16");
        }

        var declared = ReadDeclaredEncoding(bytes);
        return Canonical(declared) switch
        {
            // Real UTF-16 was recognised above, so a UTF-16 declaration here sits on 8-bit text, a common
            // result of serializing to a string and saving it as UTF-8.
            null or "utf-8" or "us-ascii" or "utf-16" => Utf8OrFallback(bytes, fallback, 0),
            "iso-8859-1" => new DecodedXml(new SingleByteReader(bytes, Latin1), "ISO-8859-1"),
            "windows-1252" => new DecodedXml(new SingleByteReader(bytes, Windows1252), "Windows-1252"),
            "iso-8859-15" => new DecodedXml(new SingleByteReader(bytes, Latin9), "ISO-8859-15"),
            _ when IsSameEncoding(declared!, fallback) => new DecodedXml(Reader(bytes, fallback!), fallback!.WebName),
            _ => throw new IsoXmlFormatException(
                $"The file declares the encoding '{declared}', which is not built in. Convert it to UTF-8, or set LoadOptions.Encoding "
                + "to that encoding (on .NET, after Encoding.RegisterProvider(CodePagesEncodingProvider.Instance))."),
        };
    }

    /// <summary>Whether a declared code page is the one the caller gave, so that it can be read although it is not built in.</summary>
    private static bool IsSameEncoding(string declared, Encoding? fallback)
    {
        if (fallback is null)
        {
            return false;
        }

        try
        {
            return Encoding.GetEncoding(declared).CodePage == fallback.CodePage;
        }
        catch (ArgumentException)
        {
            // Unknown to this runtime, or the code page provider is not registered.
            return false;
        }
    }

    private static DecodedXml Utf8OrFallback(ArraySegment<byte> bytes, Encoding? fallback, int bomLength)
    {
        var invalid = FindInvalidUtf8(bytes, bomLength);
        if (invalid is null)
        {
            return new DecodedXml(Reader(bytes, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)), null);
        }

        if (fallback is not null)
        {
            return new DecodedXml(Reader(bytes, fallback), fallback.WebName, invalid, ReadWithFallback: true);
        }

        // Replaced here rather than by the decoder, whose rules differ between .NET and .NET Framework.
        return new DecodedXml(Reader(ReplaceInvalidUtf8(bytes), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)), null, invalid);
    }

    /// <summary>A copy of the bytes with each maximal invalid part replaced by the UTF-8 encoding of U+FFFD.</summary>
    private static ArraySegment<byte> ReplaceInvalidUtf8(ArraySegment<byte> bytes)
    {
        var data = bytes.Array!;
        var end = bytes.Offset + bytes.Count;
        using var result = new MemoryStream(bytes.Count + 16);
        var i = bytes.Offset;
        while (i < end)
        {
            var length = ValidSequenceLength(data, i, end);
            if (length > 0)
            {
                result.Write(data, i, length);
                i += length;
            }
            else
            {
                result.WriteByte(0xEF);
                result.WriteByte(0xBF);
                result.WriteByte(0xBD);
                i += InvalidPartLength(data, i, end);
            }
        }

        return new ArraySegment<byte>(result.GetBuffer(), 0, (int)result.Length);
    }

    /// <summary>
    /// Finds the places that are not valid UTF-8 (RFC 3629: no overlong forms, no surrogates, nothing above
    /// U+10FFFF), without building the text. Places are counted as .NET replaces them: one for each maximal
    /// invalid part, i.e. a lead byte with the continuation bytes that fit it so far, or a single other byte.
    /// </summary>
    private static InvalidUtf8? FindInvalidUtf8(ArraySegment<byte> bytes, int offsetInFile)
    {
        var data = bytes.Array!;
        var end = bytes.Offset + bytes.Count;
        var count = 0;
        var first = -1;
        var multiByte = false;
        var i = bytes.Offset;
        while (i < end)
        {
            var length = ValidSequenceLength(data, i, end);
            if (length > 0)
            {
                multiByte |= length > 1;
                i += length;
                continue;
            }

            if (count++ == 0)
            {
                first = i - bytes.Offset + offsetInFile;
            }

            i += InvalidPartLength(data, i, end);
        }

        return count == 0 ? null : new InvalidUtf8(count, first, multiByte);
    }

    /// <summary>The length of the valid UTF-8 sequence at <paramref name="i"/>, or 0 if there is none.</summary>
    private static int ValidSequenceLength(byte[] data, int i, int end)
    {
        if (data[i] < 0x80)
        {
            return 1;
        }

        var (length, low, high) = LeadByte(data[i]);
        if (length == 0 || i + length > end || data[i + 1] < low || data[i + 1] > high)
        {
            return 0;
        }

        for (var k = 2; k < length; k++)
        {
            if (data[i + k] is < 0x80 or > 0xBF)
            {
                return 0;
            }
        }

        return length;
    }

    /// <summary>The length of the maximal invalid part at <paramref name="i"/>, which .NET replaces by one U+FFFD.</summary>
    private static int InvalidPartLength(byte[] data, int i, int end)
    {
        var (length, low, high) = LeadByte(data[i]);
        if (length == 0 || i + 1 >= end || data[i + 1] < low || data[i + 1] > high)
        {
            return 1;
        }

        var n = 2;
        while (n < length && i + n < end && data[i + n] is >= 0x80 and <= 0xBF)
        {
            n++;
        }

        return n;
    }

    /// <summary>
    /// The sequence length a lead byte starts (0 if it cannot start one) and the allowed range of the second
    /// byte, which excludes overlong forms, surrogates and code points above U+10FFFF.
    /// </summary>
    private static (int Length, byte Low, byte High) LeadByte(byte b)
    {
        int length;
        byte low = 0x80;
        byte high = 0xBF;
        switch (b)
        {
            case >= 0xC2 and <= 0xDF:
                length = 2;
                break;
            case 0xE0:
                length = 3;
                low = 0xA0;
                break;
            case 0xED:
                length = 3;
                high = 0x9F;
                break;
            case >= 0xE1 and <= 0xEF:
                length = 3;
                break;
            case 0xF0:
                length = 4;
                low = 0x90;
                break;
            case 0xF4:
                length = 4;
                high = 0x8F;
                break;
            case >= 0xF1 and <= 0xF3:
                length = 4;
                break;
            default:
                return (0, 0, 0);
        }

        return (length, low, high);
    }

    private static StreamReader Reader(ArraySegment<byte> bytes, Encoding encoding) =>
        new(new MemoryStream(bytes.Array!, bytes.Offset, bytes.Count, writable: false), encoding, detectEncodingFromByteOrderMarks: false);

    private static string? Canonical(string? name)
    {
        if (name is null)
        {
            return null;
        }

        return name.ToUpperInvariant() switch
        {
            "UTF-8" or "UTF8" => "utf-8",
            "US-ASCII" or "ASCII" => "us-ascii",
            "UTF-16" or "UTF16" or "UTF-16LE" or "UTF-16BE" or "UNICODE" or "UCS-2" or "ISO-10646-UCS-2"
                or "UTF-32" or "UTF32" or "UTF-32LE" or "UTF-32BE" or "UCS-4" or "ISO-10646-UCS-4" => "utf-16",
            "ISO-8859-1" or "ISO8859-1" or "ISO_8859-1" or "LATIN1" or "LATIN-1" or "L1" or "CP819" or "IBM819" => "iso-8859-1",
            "WINDOWS-1252" or "CP1252" or "CP-1252" or "X-CP1252" => "windows-1252",
            "ISO-8859-15" or "ISO8859-15" or "ISO_8859-15" or "LATIN-9" or "LATIN9" => "iso-8859-15",
            _ => name,
        };
    }

    /// <summary>Reads the <c>encoding</c> pseudo-attribute of the XML declaration, which is always ASCII.</summary>
    private static string? ReadDeclaredEncoding(ArraySegment<byte> bytes)
    {
        // '<?xml' followed by whitespace; '<?xml-stylesheet' and the like are other processing instructions.
        if (!StartsWith(bytes, (byte)'<', (byte)'?', (byte)'x', (byte)'m', (byte)'l')
            || bytes.Count < 6
            || bytes.Array![bytes.Offset + 5] is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
        {
            return null;
        }

        var end = Math.Min(bytes.Count, 512);
        var length = 0;
        while (length < end && bytes.Array![bytes.Offset + length] != (byte)'>')
        {
            length++;
        }

        var declaration = Encoding.ASCII.GetString(bytes.Array!, bytes.Offset, length);
        var index = declaration.IndexOf("encoding", StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var i = index + "encoding".Length;
        while (i < declaration.Length && (declaration[i] is ' ' or '\t' or '\r' or '\n' or '='))
        {
            i++;
        }

        if (i >= declaration.Length || declaration[i] is not ('"' or '\''))
        {
            return null;
        }

        var quote = declaration[i];
        var close = declaration.IndexOf(quote, i + 1);
        return close < 0 ? null : declaration.Substring(i + 1, close - i - 1).Trim();
    }

    private static ArraySegment<byte> Slice(ArraySegment<byte> bytes, int skip) =>
        new(bytes.Array!, bytes.Offset + skip, bytes.Count - skip);

    private static bool StartsWith(ArraySegment<byte> bytes, params byte[] prefix)
    {
        if (bytes.Count < prefix.Length)
        {
            return false;
        }

        for (var i = 0; i < prefix.Length; i++)
        {
            if (bytes.Array![bytes.Offset + i] != prefix[i])
            {
                return false;
            }
        }

        return true;
    }

    private static char[] BuildTable(Action<char[]>? adjust)
    {
        var table = new char[256];
        for (var i = 0; i < table.Length; i++)
        {
            table[i] = (char)i;
        }

        adjust?.Invoke(table);
        return table;
    }

    /// <summary>Reads 8-bit text through a table of 256 characters.</summary>
    private sealed class SingleByteReader(ArraySegment<byte> bytes, char[] table) : TextReader
    {
        private int _position;

        public override int Peek() => _position < bytes.Count ? table[bytes.Array![bytes.Offset + _position]] : -1;

        public override int Read() => _position < bytes.Count ? table[bytes.Array![bytes.Offset + _position++]] : -1;

        public override int Read(char[] buffer, int index, int count)
        {
            var n = Math.Min(count, bytes.Count - _position);
            for (var i = 0; i < n; i++)
            {
                buffer[index + i] = table[bytes.Array![bytes.Offset + _position + i]];
            }

            _position += n;
            return n;
        }
    }
}
