using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Geometry;

/// <summary>
/// The binary point file (<c>PNTnnnnn.BIN</c>, version 4): one record per point with the values of the attributes the
/// naming <c>PNT</c> writes empty, in the order A (1 byte), C (8), D (8), E (4), F (1), H (2), I (2), little-endian;
/// latitude and longitude as signed integers in 10⁻¹⁶ degrees, height as a signed integer in millimetres, accuracies
/// as unsigned integers in millimetres. The layout is that of isoxml-go and the Java ISOXML parser, which agree; the
/// standard's own description is not available to us.
/// </summary>
internal static class PointFileFormat
{
    /// <summary>The fields in file order, with their attributes and sizes in bytes.</summary>
    public static readonly (PointFileFields Field, string Attribute, int Size)[] Layout =
    [
        (PointFileFields.Type, "A", 1),
        (PointFileFields.Latitude, "C", 8),
        (PointFileFields.Longitude, "D", 8),
        (PointFileFields.Height, "E", 4),
        (PointFileFields.Colour, "F", 1),
        (PointFileFields.HorizontalAccuracy, "H", 2),
        (PointFileFields.VerticalAccuracy, "I", 2),
    ];

    private static readonly BigInteger Scale = BigInteger.Pow(10, 16);

    private static readonly BigInteger Thousand = new(1000);

    /// <summary>The fields a point file holds: the attributes the point writes empty.</summary>
    public static PointFileFields FieldsOf(IsoPoint point)
    {
        var fields = PointFileFields.None;
        foreach (var (field, attribute, _) in Layout)
        {
            if (point.IsEmpty(attribute))
            {
                fields |= field;
            }
        }

        return fields;
    }

    /// <summary>The size of one record in bytes.</summary>
    public static int RecordSize(PointFileFields fields)
    {
        var size = 0;
        foreach (var (field, _, bytes) in Layout)
        {
            if ((fields & field) != 0)
            {
                size += bytes;
            }
        }

        return size;
    }

    /// <summary>
    /// Decodes the whole records of a file. A value the file does not hold comes from <paramref name="template"/>; a
    /// position missing from both is 0.
    /// </summary>
    public static List<PointRecord> Decode(ReadOnlySpan<byte> data, PointFileFields fields, PointRecord template)
    {
        var size = RecordSize(fields);
        var points = new List<PointRecord>(data.Length / size);
        for (var offset = 0; offset + size <= data.Length; offset += size)
        {
            var record = data.Slice(offset, size);
            var point = template;
            foreach (var (field, _, bytes) in Layout)
            {
                if ((fields & field) == 0)
                {
                    continue;
                }

                var value = record.Slice(0, bytes);
                record = record.Slice(bytes);
                point = field switch
                {
                    PointFileFields.Type => point with { Type = (IsoPointType)value[0] },
                    PointFileFields.Latitude => point with { Latitude = FromFixedPoint(BinaryPrimitives.ReadInt64LittleEndian(value)) },
                    PointFileFields.Longitude => point with { Longitude = FromFixedPoint(BinaryPrimitives.ReadInt64LittleEndian(value)) },
                    PointFileFields.Height => point with { Height = BinaryPrimitives.ReadInt32LittleEndian(value) },
                    PointFileFields.Colour => point with { Colour = value[0] },
                    PointFileFields.HorizontalAccuracy => point with { HorizontalAccuracy = BinaryPrimitives.ReadUInt16LittleEndian(value) / 1000.0 },
                    _ => point with { VerticalAccuracy = BinaryPrimitives.ReadUInt16LittleEndian(value) / 1000.0 },
                };
            }

            points.Add(point);
        }

        return points;
    }

    /// <summary>Encodes records; the caller has checked that each holds every field in range.</summary>
    public static byte[] Encode(IReadOnlyList<PointRecord> points, PointFileFields fields)
    {
        var size = RecordSize(fields);
        var data = new byte[points.Count * size];
        var offset = 0;
        foreach (var point in points)
        {
            foreach (var (field, _, bytes) in Layout)
            {
                if ((fields & field) == 0)
                {
                    continue;
                }

                var target = data.AsSpan(offset, bytes);
                switch (field)
                {
                    case PointFileFields.Type: target[0] = (byte)point.Type!.Value; break;
                    case PointFileFields.Latitude: BinaryPrimitives.WriteInt64LittleEndian(target, ToFixedPoint(point.Latitude)); break;
                    case PointFileFields.Longitude: BinaryPrimitives.WriteInt64LittleEndian(target, ToFixedPoint(point.Longitude)); break;
                    case PointFileFields.Height: BinaryPrimitives.WriteInt32LittleEndian(target, checked((int)point.Height!.Value)); break;
                    case PointFileFields.Colour: target[0] = point.Colour!.Value; break;
                    case PointFileFields.HorizontalAccuracy: BinaryPrimitives.WriteUInt16LittleEndian(target, ToMillimetres(point.HorizontalAccuracy!.Value)); break;
                    default: BinaryPrimitives.WriteUInt16LittleEndian(target, ToMillimetres(point.VerticalAccuracy!.Value)); break;
                }

                offset += bytes;
            }
        }

        return data;
    }

    /// <summary>An accuracy in metres as whole millimetres, rounded half away from zero, computed exactly; 0 to 65 m fits.</summary>
    public static ushort ToMillimetres(double metres) => (ushort)ScaleExactly(metres, Thousand);

    /// <summary>The double nearest to <paramref name="value"/> × 10⁻¹⁶ (ties to even), computed exactly.</summary>
    public static double FromFixedPoint(long value)
    {
        if (value == 0)
        {
            return 0;
        }

        var magnitude = BigInteger.Abs(value);

        // Find k with 2^54 <= magnitude × 2^k / 10^16 < 2^55: a quotient with two bits beyond a double's 53. A long is
        // below 2^63 and 10^16 above 2^53, so k is always positive.
        var k = 55 - (BitLength(magnitude) - BitLength(Scale));
        BigInteger quotient, remainder;
        while (true)
        {
            quotient = BigInteger.DivRem(magnitude << k, Scale, out remainder);
            var bits = BitLength(quotient);
            if (bits == 55)
            {
                break;
            }

            k += bits > 55 ? -1 : 1;
        }

        // Keep 53 bits, rounding half to even: the two extra bits, and whether anything remains below them.
        var extra = (int)(quotient & 3);
        var mantissa = quotient >> 2;
        if (extra == 3 || (extra == 2 && (!remainder.IsZero || !mantissa.IsEven)))
        {
            mantissa += 1;
        }

        var result = (double)mantissa * PowerOfTwo(-(k - 2));
        return value < 0 ? -result : result;
    }

    /// <summary><paramref name="value"/> in 10⁻¹⁶ units, rounded half away from zero, computed exactly.</summary>
    public static long ToFixedPoint(double value) => (long)ScaleExactly(value, Scale);

    /// <summary><paramref name="value"/> × <paramref name="factor"/>, rounded half away from zero, computed exactly.</summary>
    private static BigInteger ScaleExactly(double value, BigInteger factor)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        var negative = bits < 0;
        var exponent = (int)((bits >> 52) & 0x7FF);
        var fraction = bits & 0xFFFFFFFFFFFFFL;
        if (exponent == 0 && fraction == 0)
        {
            return BigInteger.Zero;
        }

        // value = mantissa × 2^shift exactly.
        var mantissa = exponent == 0 ? fraction : fraction | (1L << 52);
        var shift = (exponent == 0 ? 1 : exponent) - 1075;
        var scaled = mantissa * factor;
        BigInteger result;
        if (shift >= 0)
        {
            result = scaled << shift;
        }
        else
        {
            var divisor = BigInteger.One << -shift;
            result = BigInteger.DivRem(scaled, divisor, out var remainder);
            if (remainder * 2 >= divisor)
            {
                result += 1;
            }
        }

        return negative ? -result : result;
    }

    private static double PowerOfTwo(int exponent) => BitConverter.Int64BitsToDouble((long)(exponent + 1023) << 52);

    private static int BitLength(BigInteger value)
    {
        var bytes = value.ToByteArray();
        var top = bytes[^1];
        var length = (bytes.Length - 1) * 8;
        if (top == 0)
        {
            return length;
        }

        while (top != 0)
        {
            length++;
            top >>= 1;
        }

        return length;
    }
}
