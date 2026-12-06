namespace AgriSharp.IsoXml.Geometry;

/// <summary>A position on the earth in WGS 84.</summary>
/// <param name="Latitude">The latitude in degrees, positive to the north.</param>
/// <param name="Longitude">The longitude in degrees, positive to the east.</param>
/// <param name="Altitude">The altitude in metres, if known.</param>
public readonly record struct GeoPosition(double Latitude, double Longitude, double? Altitude = null);
