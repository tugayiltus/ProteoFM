using ProteoFM.Modules.FieldService;

namespace ProteoFM.UnitTests;

public sealed class MapPointTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(0, 0, 0, 1, 111.2)]
    [InlineData(0, 179.5, 0, -179.5, 111.2)]
    [InlineData(90, 0, -90, 0, 20015.1)]
    [InlineData(52.52, 13.405, 48.137, 11.575, 504.4)]
    public void TheDistanceIsTheStraightLineOnTheEarth(
        double latitude, double longitude, double otherLatitude, double otherLongitude, double expected)
    {
        var point = new MapPoint(latitude, longitude);
        var other = new MapPoint(otherLatitude, otherLongitude);

        Assert.Equal(expected, point.KilometersTo(other), 1.0);
        Assert.Equal(point.KilometersTo(other), other.KilometersTo(point), 0.001);
    }
}
