namespace ProteoFM.Modules.FieldRules;

/// <summary>How a measured position lies to the border around the center.</summary>
public enum PlaceOutcome
{
    /// <summary>The whole circle of accuracy is within the radius.</summary>
    Inside,

    /// <summary>Nothing of the circle of accuracy is within the radius.</summary>
    Outside,

    /// <summary>The circle of accuracy crosses the border or is far too large, so nobody can tell.</summary>
    Uncertain,
}

/// <summary>Computes distances on a sphere. The error against the real shape of the earth is below one percent.</summary>
public static class PlaceMath
{
    public const double LargestLatitude = 90;
    public const double LargestLongitude = 180;

    /// <summary>A device that is less exact than this knows nothing about the place.</summary>
    public const double LargestAccuracyMeters = 100_000;

    private const double EarthRadiusMeters = 6_371_008.8;

    public static double DistanceMeters(double latitude, double longitude, double otherLatitude, double otherLongitude)
    {
        var first = double.DegreesToRadians(latitude);
        var second = double.DegreesToRadians(otherLatitude);
        var halfLatitude = Math.Sin((second - first) / 2);
        var halfLongitude = Math.Sin(double.DegreesToRadians(otherLongitude - longitude) / 2);
        var chord = (halfLatitude * halfLatitude) + (Math.Cos(first) * Math.Cos(second) * halfLongitude * halfLongitude);

        // Rounding can take the value a little above one for two opposite points.
        return 2 * EarthRadiusMeters * Math.Asin(Math.Sqrt(Math.Min(1, chord)));
    }

    public static PlaceOutcome Judge(double distanceMeters, double accuracyMeters, double radiusMeters)
    {
        if (accuracyMeters > LargestAccuracyMeters)
        {
            return PlaceOutcome.Uncertain;
        }

        if (distanceMeters + accuracyMeters <= radiusMeters)
        {
            return PlaceOutcome.Inside;
        }

        return distanceMeters - accuracyMeters > radiusMeters ? PlaceOutcome.Outside : PlaceOutcome.Uncertain;
    }
}
