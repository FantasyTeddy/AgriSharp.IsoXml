using System;
using System.Collections;
using System.Collections.Generic;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// A record to write to a TimeLog with <see cref="TimeLogWriter.WriteAsync"/> or <see cref="PendingTimeLog.WriteAsync"/>.
/// The writer copies what it needs, so one entry can be changed and written again for each record.
/// </summary>
/// <remarks>
/// <para>
/// The writer writes the position fields the header logs, and requires a value for each of them. Fields the header
/// fixes or does not have are not written, even if they differ from the header's fixed value, so an entry can carry
/// everything a receiver knows.
/// </para>
/// <para>
/// The file holds whole units, and the standard does not say how to get there. Latitude and longitude are rounded to
/// 1e-7 degrees, half away from zero, as isoxml-go does (it reports that IO-Tool truncates). The dilutions of
/// precision are rounded to tenths the same way, and times are truncated to whole milliseconds; these are choices of
/// this library.
/// </para>
/// <para>
/// The values are written in the order given; a definition may appear twice; <see cref="TimeLogRecord.TryGetValue"/> and <see cref="TimeLogReader.ReadStatesAsync"/> then use the later value.
/// </para>
/// </remarks>
public sealed class TimeLogEntry
{
    /// <summary>
    /// The time of the record, as the task controller's clock shows it, with <see cref="DateTimeKind.Unspecified"/>; the
    /// file does not state the clock's time zone (see <see cref="TimeLogRecord.Time"/>). The file holds whole
    /// milliseconds; finer parts are dropped. From 1980-01-01 to the end of 2159-06-06.
    /// </summary>
    public DateTime Time { get; set; }

    /// <summary>
    /// The position; with its altitude if the header logs the altitude, in millimetres within the range of an
    /// <see cref="int"/> (the binary field).
    /// </summary>
    public GeoPosition? Position { get; set; }

    /// <summary>How the position was determined.</summary>
    public IsoPositionStatus? PositionStatus { get; set; }

    /// <summary>The position dilution of precision, 0 to 99.9; the file holds tenths.</summary>
    public double? Pdop { get; set; }

    /// <summary>The horizontal dilution of precision, 0 to 99.9; the file holds tenths.</summary>
    public double? Hdop { get; set; }

    /// <summary>The number of satellites, 0 to 254.</summary>
    public byte? Satellites { get; set; }

    /// <summary>
    /// The GPS time with <see cref="DateTimeKind.Utc"/>, from 1980-01-01; the file holds the whole milliseconds since
    /// midnight (PTN <c>GpsUtcTime</c>) and the days since 1980-01-01 (PTN <c>GpsUtcDate</c>).
    /// </summary>
    public DateTime? GpsUtcTime { get; set; }

    /// <summary>The values to log in the record, in the order they are written; usually those that changed or are due.</summary>
    public TimeLogValueCollection Values { get; } = new();
}

/// <summary>The values of a <see cref="TimeLogEntry"/>.</summary>
public sealed class TimeLogValueCollection : IReadOnlyList<TimeLogValue>
{
    private readonly List<TimeLogValue> _values = [];

    internal TimeLogValueCollection()
    {
    }

    /// <summary>The number of values.</summary>
    public int Count => _values.Count;

    /// <summary>Gets a value by its position.</summary>
    public TimeLogValue this[int index] => _values[index];

    /// <summary>
    /// Adds a raw value (before scaling by its DDI's resolution) for <paramref name="definition"/>, which must be one of
    /// the writer's header's <see cref="TimeLogHeader.ValueDefinitions"/>.
    /// </summary>
    public void Add(TimeLogValueDefinition definition, int value)
    {
        Guard.NotNull(definition);
        _values.Add(new TimeLogValue(definition, value));
    }

    /// <summary>Removes all values, to fill the entry for the next record.</summary>
    public void Clear() => _values.Clear();

    /// <inheritdoc/>
    public IEnumerator<TimeLogValue> GetEnumerator() => _values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
