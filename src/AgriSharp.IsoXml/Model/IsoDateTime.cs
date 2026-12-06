using System;
using System.Globalization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A date and time as a task data file holds it: the value as written, and its offset from UTC if the file states one.
/// Files often hold local times without an offset; <see cref="ToDateTimeOffset"/> makes the caller choose how to read
/// such a time.
/// </summary>
public readonly struct IsoDateTime : IEquatable<IsoDateTime>
{
    private static readonly TimeSpan MaxOffset = TimeSpan.FromHours(14);

    private static void CheckOffset(TimeSpan offset, string parameterName)
    {
        if (offset.Ticks % TimeSpan.TicksPerMinute != 0 || offset > MaxOffset || offset < -MaxOffset)
        {
            throw new ArgumentOutOfRangeException(parameterName, offset, "The offset must be whole minutes, at most 14 hours.");
        }
    }

    /// <summary>Creates a date and time.</summary>
    /// <param name="value">
    /// The date and time. Without <paramref name="offset"/>, a value with <see cref="DateTimeKind.Utc"/> is UTC (offset
    /// zero), and one with <see cref="DateTimeKind.Unspecified"/> has no known offset.
    /// </param>
    /// <param name="offset">The offset from UTC, or <see langword="null"/> if it is not known.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="value"/> is a local time (<see cref="DateTimeKind.Local"/>) and no offset is given, as the
    /// computer's time zone is rarely the one meant; or it is UTC and the offset is not zero.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The offset is not whole minutes, or more than 14 hours.</exception>
    public IsoDateTime(DateTime value, TimeSpan? offset = null)
    {
        if (offset is { } given)
        {
            CheckOffset(given, nameof(offset));

            if (value.Kind == DateTimeKind.Utc && given != TimeSpan.Zero)
            {
                throw new ArgumentException("A UTC value has the offset zero.", nameof(offset));
            }
        }
        else if (value.Kind == DateTimeKind.Utc)
        {
            offset = TimeSpan.Zero;
        }
        else if (value.Kind == DateTimeKind.Local)
        {
            throw new ArgumentException("A local time needs an explicit offset; the computer's time zone is rarely the one meant.", nameof(value));
        }

        Value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        Offset = offset;
    }

    /// <summary>The date and time as written, with <see cref="DateTimeKind.Unspecified"/>.</summary>
    public DateTime Value { get; }

    /// <summary>The offset from UTC, or <see langword="null"/> if the file does not state one.</summary>
    public TimeSpan? Offset { get; }

    /// <summary>Converts a <see cref="DateTimeOffset"/>, keeping its offset.</summary>
    public static implicit operator IsoDateTime(DateTimeOffset value) => FromDateTimeOffset(value);

    /// <summary>Whether two values are equal: the same value as written and the same offset.</summary>
    public static bool operator ==(IsoDateTime left, IsoDateTime right) => left.Equals(right);

    /// <summary>Whether two values differ in the value as written or in the offset.</summary>
    public static bool operator !=(IsoDateTime left, IsoDateTime right) => !left.Equals(right);

    /// <summary>Converts a <see cref="DateTimeOffset"/>, keeping its offset.</summary>
    public static IsoDateTime FromDateTimeOffset(DateTimeOffset value) => new(value.DateTime, value.Offset);

    /// <summary>The point in time, using <paramref name="assumedOffset"/> if the value has no offset of its own.</summary>
    /// <param name="assumedOffset">
    /// The offset to assume for a time without one, e.g. that of the task controller's time zone; it is not used if the
    /// value has an offset.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="assumedOffset"/> is not whole minutes or more than 14 hours, or the point in time, in UTC, lies
    /// before the year 1 or after the year 9999.
    /// </exception>
    public DateTimeOffset ToDateTimeOffset(TimeSpan assumedOffset)
    {
        CheckOffset(assumedOffset, nameof(assumedOffset));
        return new(Value, Offset ?? assumedOffset);
    }

    /// <inheritdoc/>
    public bool Equals(IsoDateTime other) => Value == other.Value && Offset == other.Offset;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is IsoDateTime other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => (Value, Offset).GetHashCode();

    /// <summary>
    /// Formats the value as ISO 8601: <c>2026-12-05T08:30:00</c> without an offset, <c>2026-12-05T08:30:00+01:00</c> with
    /// one, and <c>2026-12-05T08:30:00Z</c> for UTC.
    /// </summary>
    public override string ToString()
    {
        var text = Value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
        if (Offset is not { } offset)
        {
            return text;
        }

        return offset == TimeSpan.Zero
            ? text + "Z"
            : text + (offset < TimeSpan.Zero ? "-" : "+") + offset.Duration().ToString(@"hh\:mm", CultureInfo.InvariantCulture);
    }
}
