using System.Diagnostics.CodeAnalysis;

namespace AgriSharp.IsoXml.Geometry;

/// <summary>
/// A position on the earth in WGS 84; e.g. <c>new GeoPosition(47.5, 8.5)</c>,
/// <c>new GeoPosition(47.5, 8.5, altitude: 432_100)</c> (432.1 m) or
/// <c>new GeoPosition { Latitude = 47.5, Longitude = 8.5 }</c>.
/// </summary>
public readonly record struct GeoPosition
{
    /// <summary>Creates a position.</summary>
    /// <param name="latitude">The latitude in degrees, positive to the north.</param>
    /// <param name="longitude">The longitude in degrees, positive to the east.</param>
    /// <param name="altitude">The altitude in whole millimetres (the unit of TimeLog files according to the implementations we know), if known.</param>
    [SetsRequiredMembers]
    public GeoPosition(double latitude, double longitude, long? altitude = null)
    {
        Latitude = latitude;
        Longitude = longitude;
        Altitude = altitude;
    }

    /// <summary>The latitude in degrees, positive to the north.</summary>
    public required double Latitude { get; init; }

    /// <summary>The longitude in degrees, positive to the east.</summary>
    public required double Longitude { get; init; }

    /// <summary>The altitude in whole millimetres (the unit of TimeLog files according to the implementations we know), if known.</summary>
    public long? Altitude { get; init; }

    /// <summary>Deconstructs the position.</summary>
    /// <param name="latitude">The latitude in degrees.</param>
    /// <param name="longitude">The longitude in degrees.</param>
    /// <param name="altitude">The altitude in millimetres, if known.</param>
    public void Deconstruct(out double latitude, out double longitude, out long? altitude)
    {
        latitude = Latitude;
        longitude = Longitude;
        altitude = Altitude;
    }
}
