using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Geometry;

/// <summary>
/// The values of one point: its position and, where stated, its type, height, colour and accuracies. Returned by
/// <see cref="TaskDataSet.ReadPointsAsync"/> and
/// <see cref="TaskDataSet.ReadPointFileAsync"/>, and passed to <see cref="TaskDataSet.SetPointFile"/>; e.g.
/// <c>new PointRecord(47.5, 8.5) { Height = 410_000 }</c>.
/// </summary>
/// <remarks>
/// A value is <see langword="null"/> where it is not stated. Units of the height and accuracies are those of the
/// implementations we know; the schema gives none.
/// </remarks>
public readonly record struct PointRecord
{
    /// <summary>Creates a point at a position.</summary>
    /// <param name="latitude">The latitude in degrees, −90 to 90.</param>
    /// <param name="longitude">The longitude in degrees, −180 to 180.</param>
    [SetsRequiredMembers]
    public PointRecord(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
    }

    /// <summary>The latitude in degrees, −90 to 90 (PNT.C).</summary>
    public required double Latitude { get; init; }

    /// <summary>The longitude in degrees, −180 to 180 (PNT.D).</summary>
    public required double Longitude { get; init; }

    /// <summary>What the point is (PNT.A).</summary>
    public IsoPointType? Type { get; init; }

    /// <summary>
    /// The height, −2147483647 to 2147483647 (PNT.E); in millimetres according to the implementations we know, as
    /// <see cref="IsoPoint.Height"/> and <see cref="GeoPosition.Altitude"/>.
    /// </summary>
    public long? Height { get; init; }

    /// <summary>The colour, 0 to 254 (PNT.F).</summary>
    /// <remarks>
    /// The schema states no meaning. isoxml-go has helpers that treat it as a colour index of the virtual terminal
    /// (ISO 11783-6); published colour tables differ for codes 232 and above. The library does not map it to a colour.
    /// </remarks>
    public byte? Colour { get; init; }

    /// <summary>
    /// The horizontal accuracy, 0 to 65 (PNT.H); in metres according to the implementations we know, which hold it in
    /// whole millimetres in a point file.
    /// </summary>
    public double? HorizontalAccuracy { get; init; }

    /// <summary>
    /// The vertical accuracy, 0 to 65 (PNT.I); in metres according to the implementations we know, which hold it in
    /// whole millimetres in a point file.
    /// </summary>
    public double? VerticalAccuracy { get; init; }
}

/// <summary>Points read from the set, in order, with the problems found while reading them.</summary>
public sealed class PointList : IReadOnlyList<PointRecord>
{
    private readonly List<PointRecord> _points;
    private readonly List<IsoPoint> _sources;

    internal PointList(List<PointRecord> points, List<IsoPoint> sources, IReadOnlyList<Diagnostic> diagnostics)
    {
        _points = points;
        _sources = sources;
        Diagnostics = diagnostics;
    }

    /// <summary>The number of points.</summary>
    public int Count => _points.Count;

    /// <summary>
    /// What was found while reading: a binary point file that ends within a point or holds values outside the
    /// schema's range, a point without a position (left out), or a point whose point file has an unknown layout (left
    /// out, with the points of its file).
    /// </summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    /// <summary>The point at an index.</summary>
    /// <param name="index">The index, from 0.</param>
    public PointRecord this[int index] => _points[index];

    /// <summary>
    /// The point element a point comes from: the point itself, or for a point of a binary point file the element that
    /// names the file.
    /// </summary>
    /// <param name="index">The index of the point, from 0.</param>
    /// <returns>The element.</returns>
    public IsoPoint SourceOf(int index) => _sources[index];

    /// <inheritdoc/>
    public IEnumerator<PointRecord> GetEnumerator() => _points.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
