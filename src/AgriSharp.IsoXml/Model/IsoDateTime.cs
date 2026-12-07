using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A date and time as a task data file holds it: the value as written, and its offset from UTC if the file states one.
/// Files often hold local times without an offset; <see cref="ToDateTimeOffset"/> makes the caller choose how to read
/// such a time.
/// </summary>
public readonly struct IsoDateTime : IEquatable<IsoDateTime>
{
    private static readonly TimeSpan MaxOffset = TimeSpan.FromHours(14);

    private static readonly Regex Pattern = new(
        @"^([0-9]{4})-([0-9]{2})-([0-9]{2})T([0-9]{2}):([0-9]{2}):([0-9]{2})(?:\.([0-9]+))?(Z|([+-])([0-9]{2}):([0-9]{2}))?\z",
        RegexOptions.CultureInvariant);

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

    /// <summary>
    /// Tries to parse an <c>xs:dateTime</c>: <c>2026-12-05T08:30:00</c>, with up to seven fraction digits of a second (more only
    /// if they are zeros), and optionally <c>Z</c> or an offset like <c>+01:00</c>.
    /// </summary>
    /// <param name="text">The text, without surrounding white space.</param>
    /// <param name="value">The value, or the default if the text is not one.</param>
    /// <returns>Whether the text is a date and time this type holds.</returns>
    /// <remarks>
    /// Refused, though <c>xs:dateTime</c> allows them: years before 1 or after 9999, the time <c>24:00:00</c>, and
    /// fractions finer than 100 nanoseconds; and white space around the value, as for the numbers of a file. An offset of
    /// <c>+00:00</c> or <c>-00:00</c> is UTC, so <see cref="ToString"/> writes it as <c>Z</c>.
    /// </remarks>
    public static bool TryParse([NotNullWhen(true)] string? text, out IsoDateTime value)
    {
        value = default;
        var match = text is null ? Match.Empty : Pattern.Match(text);
        if (!match.Success)
        {
            return false;
        }

        int Number(int group) => int.Parse(match.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture);
        var fraction = match.Groups[7].Value;
        if (fraction.Length > 7 && fraction.TrimEnd('0').Length > 7)
        {
            return false;
        }

        var (year, month, day, hour, minute, second) = (Number(1), Number(2), Number(3), Number(4), Number(5), Number(6));
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 59)
        {
            return false;
        }

        var ticks = fraction.Length == 0 ? 0 : long.Parse(fraction.Length > 7 ? fraction.Remove(7) : fraction.PadRight(7, '0'), NumberStyles.None, CultureInfo.InvariantCulture);
        var dateTime = new DateTime(year, month, day, hour, minute, second).AddTicks(ticks);

        TimeSpan? offset = null;
        if (match.Groups[8].Value == "Z")
        {
            offset = TimeSpan.Zero;
        }
        else if (match.Groups[8].Success)
        {
            var (hours, minutes) = (Number(10), Number(11));
            if (minutes > 59)
            {
                return false;
            }

            offset = new TimeSpan(hours, minutes, 0);
            if (offset > MaxOffset)
            {
                return false;
            }

            if (match.Groups[9].Value == "-")
            {
                offset = offset.Value.Negate();
            }
        }

        value = new IsoDateTime(dateTime, offset);
        return true;
    }

    /// <summary>Parses an <c>xs:dateTime</c>, as <see cref="TryParse"/> does.</summary>
    /// <param name="text">The text, without surrounding white space.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The text is not a date and time this type holds.</exception>
    public static IsoDateTime Parse(string text)
    {
        Guard.NotNull(text);
        return TryParse(text, out var value) ? value : throw new FormatException($"'{text}' is not a date and time like 2026-12-05T08:30:00.");
    }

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
