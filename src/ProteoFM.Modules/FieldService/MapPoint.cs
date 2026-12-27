using System.Text.Json.Serialization;

namespace ProteoFM.Modules.FieldService;

/// <summary>A point on the earth in degrees.</summary>
public sealed record MapPoint(
    [property: JsonRequired] double Latitude, [property: JsonRequired] double Longitude)
{
    private const double LargestLatitude = 90;
    private const double LargestLongitude = 180;
    private const double EarthKilometers = 6371;

    internal bool IsOnEarth =>
        Math.Abs(Latitude) <= LargestLatitude && Math.Abs(Longitude) <= LargestLongitude;

    internal static MapPoint? From(double? latitude, double? longitude) =>
        latitude is { } north && longitude is { } east ? new MapPoint(north, east) : null;

    /// <summary>The distance in a straight line, by the haversine formula. The way on the road is longer.</summary>
    public double KilometersTo(MapPoint other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var latitude = double.DegreesToRadians(other.Latitude - Latitude) / 2;
        var longitude = double.DegreesToRadians(other.Longitude - Longitude) / 2;
        var part = Math.Pow(Math.Sin(latitude), 2)
            + (Math.Cos(double.DegreesToRadians(Latitude)) * Math.Cos(double.DegreesToRadians(other.Latitude))
                * Math.Pow(Math.Sin(longitude), 2));
        return 2 * EarthKilometers * Math.Asin(Math.Min(1, Math.Sqrt(part)));
    }
}
