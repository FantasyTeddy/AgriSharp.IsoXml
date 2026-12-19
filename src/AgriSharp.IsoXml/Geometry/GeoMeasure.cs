using System;
using System.Collections.Generic;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Geometry;

/// <summary>
/// Measures on WGS 84 coordinates: areas, lengths and the metres of a degree; e.g.
/// <c>GeoMeasure.Area(await set.ReadRegionAsync(partfield))</c> or
/// <c>GeoMeasure.Length(await set.ReadPointsAsync(lineString.Points))</c>. Every call computes from what it is given;
/// nothing is kept between calls.
/// </summary>
/// <remarks>
/// <para>
/// Areas are those on the WGS 84 ellipsoid: each latitude is mapped to the authalic (equal-area) latitude, and the area
/// is that on the authalic sphere, with the edges of a ring as great circles of that sphere. Lengths are the sums of
/// the segment lengths on the ellipsoid, each with the curvature at the segment's mean latitude; below about 70°
/// latitude and for segments up to 10 km this is within a millimetre per kilometre of the exact geodesic length.
/// </para>
/// <para>
/// A ring may repeat its first position at its end or not; it is closed either way. A ring of fewer than three
/// different positions has no area. Shapes that cross the 180th meridian are measured correctly; shapes that enclose a
/// pole or span more than half the earth, and coordinates that are not finite, are not supported.
/// </para>
/// <para>
/// Pass positions as a typed collection, e.g. a <see cref="PointList"/>, an array or a list; a collection expression of
/// untyped <c>new(…)</c> elements fits both overloads and does not compile.
/// </para>
/// </remarks>
public static class GeoMeasure
{
    // WGS 84.
    private const double SemiMajorAxis = 6378137.0;
    private const double Flattening = 1 / 298.257223563;
    private const double EccentricitySquared = Flattening * (2 - Flattening);
    private const double DegreesToRadians = Math.PI / 180;

    private static readonly double Eccentricity = Math.Sqrt(EccentricitySquared);
    private static readonly double AuthalicPole = AuthalicQ(1);
    private static readonly double AuthalicRadiusSquared = SemiMajorAxis * SemiMajorAxis * AuthalicPole / 2;

    private interface ILatLon<in T>
    {
        double Latitude(T item);

        double Longitude(T item);
    }

    /// <summary>
    /// The area of a region in square metres: that of its outer rings less that of its holes. Overlapping outer rings
    /// count twice; holes larger than the outer rings make it negative.
    /// </summary>
    /// <param name="region">The region.</param>
    /// <returns>The area.</returns>
    public static double Area(GeoRegion region)
    {
        Guard.NotNull(region);
        var area = 0.0;
        foreach (var ring in region.Exteriors)
        {
            area += AreaOf<PointRecord, RecordLatLon>(ring);
        }

        foreach (var ring in region.Interiors)
        {
            area -= AreaOf<PointRecord, RecordLatLon>(ring);
        }

        return area;
    }

    /// <summary>The area a ring encloses, in square metres.</summary>
    /// <param name="ring">The positions of the ring, in order.</param>
    /// <returns>The area, never negative, whichever way the ring runs.</returns>
    public static double Area(IReadOnlyList<PointRecord> ring)
    {
        Guard.NotNull(ring);
        return AreaOf<PointRecord, RecordLatLon>(ring);
    }

    /// <inheritdoc cref="Area(IReadOnlyList{PointRecord})"/>
    public static double Area(IReadOnlyList<GeoPosition> ring)
    {
        Guard.NotNull(ring);
        return AreaOf<GeoPosition, PositionLatLon>(ring);
    }

    /// <summary>
    /// The length of a line through positions in order, in metres. A ring's perimeter includes the edge back to its first
    /// position only if the ring repeats that position at its end.
    /// </summary>
    /// <param name="points">The positions; fewer than two give 0.</param>
    /// <returns>The length.</returns>
    public static double Length(IReadOnlyList<PointRecord> points)
    {
        Guard.NotNull(points);
        return LengthOf<PointRecord, RecordLatLon>(points);
    }

    /// <inheritdoc cref="Length(IReadOnlyList{PointRecord})"/>
    public static double Length(IReadOnlyList<GeoPosition> points)
    {
        Guard.NotNull(points);
        return LengthOf<GeoPosition, PositionLatLon>(points);
    }

    /// <summary>How many different positions a ring has, counting at most three.</summary>
    internal static int DifferentPositions(IReadOnlyList<PointRecord> ring) => DifferentPositions<PointRecord, RecordLatLon>(ring);

    /// <summary>
    /// The metres of one degree of latitude, northwards, at a latitude on the WGS 84 ellipsoid; e.g. a grid's cell
    /// height in metres (<c>grid.CellNorthSize * GeoMeasure.MetresPerDegreeNorth(latitude)</c>) or the cell size north
    /// of cells 10 m high (<c>10 / GeoMeasure.MetresPerDegreeNorth(latitude)</c>).
    /// </summary>
    /// <remarks>
    /// The length at the latitude itself, from the ellipsoid's curvature there, as
    /// <see cref="Length(IReadOnlyList{GeoPosition})"/> measures a short segment: from about 110,574 m at the equator
    /// to about 111,694 m at the poles.
    /// </remarks>
    /// <param name="latitude">The latitude in degrees, from −90 to 90.</param>
    /// <returns>The metres per degree north.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="latitude"/> is not between −90 and 90.</exception>
    public static double MetresPerDegreeNorth(double latitude)
    {
        var (meridian, _) = Radii(CheckedLatitude(latitude) * DegreesToRadians, out _);
        return meridian * DegreesToRadians;
    }

    /// <summary>
    /// The metres of one degree of longitude, eastwards, at a latitude on the WGS 84 ellipsoid; e.g. a grid's cell
    /// width in metres (<c>grid.CellEastSize * GeoMeasure.MetresPerDegreeEast(latitude)</c>) or the cell size east of
    /// cells 10 m wide (<c>10 / GeoMeasure.MetresPerDegreeEast(latitude)</c>).
    /// </summary>
    /// <remarks>
    /// The length at the latitude itself, from the ellipsoid's curvature there, as
    /// <see cref="Length(IReadOnlyList{GeoPosition})"/> measures a short segment. It shortens towards the poles: at
    /// 50° by about 0.2 % for every 10 km north. Use the latitude of the middle of what is measured, e.g. of a grid's
    /// area.
    /// </remarks>
    /// <param name="latitude">The latitude in degrees, from −90 to 90.</param>
    /// <returns>The metres per degree east; 0 at the poles.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="latitude"/> is not between −90 and 90.</exception>
    public static double MetresPerDegreeEast(double latitude)
    {
        if (Math.Abs(CheckedLatitude(latitude)) == 90)
        {
            return 0;
        }

        var (_, primeVertical) = Radii(latitude * DegreesToRadians, out var cosLatitude);
        return primeVertical * cosLatitude * DegreesToRadians;
    }

    private static double CheckedLatitude(double latitude) =>
        latitude >= -90 && latitude <= 90
            ? latitude
            : throw new ArgumentOutOfRangeException(
                nameof(latitude), latitude, "A latitude is from -90 to 90 degrees.");

    private static int DifferentPositions<T, TL>(IReadOnlyList<T> ring)
        where TL : struct, ILatLon<T>
    {
        var latLon = default(TL);
        var count = 0;
        double lat1 = 0, lon1 = 0, lat2 = 0, lon2 = 0;
        for (var i = 0; i < ring.Count && count < 3; i++)
        {
            var lat = latLon.Latitude(ring[i]);
            var lon = latLon.Longitude(ring[i]);
            if ((count >= 1 && lat == lat1 && lon == lon1) || (count >= 2 && lat == lat2 && lon == lon2))
            {
                continue;
            }

            if (count == 0)
            {
                (lat1, lon1) = (lat, lon);
            }
            else if (count == 1)
            {
                (lat2, lon2) = (lat, lon);
            }

            count++;
        }

        return count;
    }

    private static double AreaOf<T, TL>(IReadOnlyList<T> ring)
        where TL : struct, ILatLon<T>
    {
        if (DifferentPositions<T, TL>(ring) < 3)
        {
            return 0;
        }

        // The spherical excess of the ring on the authalic sphere, as the sum over its edges of the signed area between
        // the edge and the equator: 2·atan(tan(Δλ/2)·(t1 + t2) / (1 + t1·t2)) with t = tan(β/2) of the authalic
        // latitude β.
        var latLon = default(TL);
        var n = ring.Count;
        var first = ring[0];
        var t0 = HalfAngleTangent(latLon.Latitude(first) * DegreesToRadians);
        var lon0 = latLon.Longitude(first) * DegreesToRadians;
        var (t1, lon1) = (t0, lon0);
        var sum = 0.0;
        for (var i = 1; i <= n; i++)
        {
            double t2, lon2;
            if (i == n)
            {
                (t2, lon2) = (t0, lon0);
            }
            else
            {
                t2 = HalfAngleTangent(latLon.Latitude(ring[i]) * DegreesToRadians);
                lon2 = latLon.Longitude(ring[i]) * DegreesToRadians;
            }

            var tanHalf = Math.Tan(LongitudeDifference(lon1, lon2) / 2);
            sum += 2 * Math.Atan2(tanHalf * (t1 + t2), 1 + (t1 * t2));
            (t1, lon1) = (t2, lon2);
        }

        return Math.Abs(sum) * AuthalicRadiusSquared;
    }

    private static double LengthOf<T, TL>(IReadOnlyList<T> points)
        where TL : struct, ILatLon<T>
    {
        var latLon = default(TL);
        var length = 0.0;
        for (var i = 1; i < points.Count; i++)
        {
            length += Segment(
                latLon.Latitude(points[i - 1]) * DegreesToRadians,
                latLon.Longitude(points[i - 1]) * DegreesToRadians,
                latLon.Latitude(points[i]) * DegreesToRadians,
                latLon.Longitude(points[i]) * DegreesToRadians);
        }

        return length;
    }

    // tan(β/2) of the authalic latitude β of a latitude φ.
    private static double HalfAngleTangent(double latitude)
    {
        var sinBeta = AuthalicQ(Math.Sin(latitude)) / AuthalicPole;
        var cosBeta = Math.Sqrt(Math.Max(0, 1 - (sinBeta * sinBeta)));
        return sinBeta / (1 + cosBeta);
    }

    // q(φ) of the authalic latitude, given sin φ; see Snyder, Map Projections: A Working Manual (1987), eq. 3-12.
    private static double AuthalicQ(double sinLatitude)
    {
        var es = Eccentricity * sinLatitude;
        return (1 - EccentricitySquared) * ((sinLatitude / (1 - (es * es)))
            - (Math.Log((1 - es) / (1 + es)) / (2 * Eccentricity)));
    }

    // The length of a segment between positions in radians, with the curvature at its mean latitude.
    private static double Segment(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        var (meridian, primeVertical) = Radii((latitude1 + latitude2) / 2, out var cosLatitude);
        var dy = meridian * (latitude2 - latitude1);
        var dx = primeVertical * cosLatitude * LongitudeDifference(longitude1, longitude2);
        return Hypot(dx, dy);
    }

    // The meridian and prime-vertical radii of curvature at a latitude.
    private static (double Meridian, double PrimeVertical) Radii(double latitude, out double cosLatitude)
    {
        var sin = Math.Sin(latitude);
        cosLatitude = Math.Cos(latitude);
        var w = 1 - (EccentricitySquared * sin * sin);
        var primeVertical = SemiMajorAxis / Math.Sqrt(w);
        return (primeVertical * (1 - EccentricitySquared) / w, primeVertical);
    }

    // λ2 − λ1 in radians, within −π to π, so that shapes across the 180th meridian are measured correctly.
    private static double LongitudeDifference(double longitude1, double longitude2)
    {
        var d = longitude2 - longitude1;
        if (d > Math.PI)
        {
            d -= 2 * Math.PI;
        }
        else if (d < -Math.PI)
        {
            d += 2 * Math.PI;
        }

        return d;
    }

    private static double Hypot(double x, double y) => Math.Sqrt((x * x) + (y * y));

    private readonly struct RecordLatLon : ILatLon<PointRecord>
    {
        public double Latitude(PointRecord item) => item.Latitude;

        public double Longitude(PointRecord item) => item.Longitude;
    }

    private readonly struct PositionLatLon : ILatLon<GeoPosition>
    {
        public double Latitude(GeoPosition item) => item.Latitude;

        public double Longitude(GeoPosition item) => item.Longitude;
    }
}
