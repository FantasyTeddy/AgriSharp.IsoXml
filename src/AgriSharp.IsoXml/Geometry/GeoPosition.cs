using System.Diagnostics.CodeAnalysis;

namespace AgriSharp.IsoXml.Geometry;

/// <summary>
/// A position on the earth in WGS 84; e.g. <c>new GeoPosition(47.5, 8.5)</c> or
/// <c>new GeoPosition { Latitude = 47.5, Longitude = 8.5 }</c>.
/// </summary>
public readonly record struct GeoPosition
{
    /// <summary>Creates a position.</summary>
    /// <param name="latitude">The latitude in degrees, positive to the north.</param>
    /// <param name="longitude">The longitude in degrees, positive to the east.</param>
    /// <param name="altitude">The altitude in metres, if known.</param>
    [SetsRequiredMembers]
    public GeoPosition(double latitude, double longitude, double? altitude = null)
    {
        Latitude = latitude;
        Longitude = longitude;
        Altitude = altitude;
    }

    /// <summary>The latitude in degrees, positive to the north.</summary>
    public required double Latitude { get; init; }

    /// <summary>The longitude in degrees, positive to the east.</summary>
    public required double Longitude { get; init; }

    /// <summary>The altitude in metres, if known.</summary>
    public double? Altitude { get; init; }

    /// <summary>Deconstructs the position.</summary>
    /// <param name="latitude">The latitude in degrees.</param>
    /// <param name="longitude">The longitude in degrees.</param>
    /// <param name="altitude">The altitude in metres, if known.</param>
    public void Deconstruct(out double latitude, out double longitude, out double? altitude)
    {
        latitude = Latitude;
        longitude = Longitude;
        altitude = Altitude;
    }
}
