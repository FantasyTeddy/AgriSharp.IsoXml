using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Model;

/// <summary>The value presentation of ISO 11783-10, Annex D.25, shared by the task data's and the device's presentations.</summary>
internal static class PresentedValue
{
    /// <summary>(raw + offset) × scale, or <see langword="null"/> if the offset or scale is missing or the scale is not positive.</summary>
    public static double? Of(long raw, bool hasOffset, int offset, bool hasScale, double scale) =>
        hasOffset && hasScale && scale > 0 ? ((double)raw + offset) * scale : null;

    /// <summary>
    /// The raw value that presents as <paramref name="value"/> (<see cref="RawValue.Nearest"/>), or
    /// <see langword="null"/> if the offset or scale is missing, the scale is not positive, the value is not finite, or
    /// the result is outside <see cref="int"/>.
    /// </summary>
    public static int? RawOf(double value, bool hasOffset, int offset, bool hasScale, double scale) =>
        hasOffset && hasScale && scale > 0 ? RawValue.Nearest(value, scale, offset) : null;
}
