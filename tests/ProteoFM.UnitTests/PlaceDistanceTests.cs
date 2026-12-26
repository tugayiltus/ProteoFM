using ProteoFM.Modules.FieldRules;

namespace ProteoFM.UnitTests;

public sealed class PlaceDistanceTests
{
    [Theory]
    [InlineData(0, 0, 1, 0, 111_195)]
    [InlineData(0, 0, 0, 1, 111_195)]
    [InlineData(60, 0, 60, 1, 55_597)]
    [InlineData(0, 179.5, 0, -179.5, 111_195)]
    [InlineData(0, 0, 0, 180, 20_015_115)]
    [InlineData(41, 29, 41, 29, 0)]
    public void ADistanceIsMeasuredOnTheSphere(
        double latitude, double longitude, double otherLatitude, double otherLongitude, double expected) =>
        Assert.Equal(expected, PlaceMath.DistanceMeters(latitude, longitude, otherLatitude, otherLongitude), tolerance: 1);

    [Theory]
    [InlineData(100, 10, PlaceOutcome.Inside)]
    [InlineData(450, 10, PlaceOutcome.Outside)]
    [InlineData(295, 20, PlaceOutcome.Uncertain)]
    [InlineData(305, 20, PlaceOutcome.Uncertain)]
    [InlineData(280, 20, PlaceOutcome.Inside)]
    [InlineData(280.1, 20, PlaceOutcome.Uncertain)]
    [InlineData(320, 20, PlaceOutcome.Uncertain)]
    [InlineData(320.1, 20, PlaceOutcome.Outside)]
    [InlineData(0, 400, PlaceOutcome.Uncertain)]
    [InlineData(500_000, 100_000, PlaceOutcome.Outside)]
    [InlineData(500_000, 100_000.1, PlaceOutcome.Uncertain)]
    [InlineData(500_000, double.MaxValue, PlaceOutcome.Uncertain)]
    public void TheCircleOfAccuracyDecidesAtTheBorder(double distance, double accuracy, PlaceOutcome expected) =>
        Assert.Equal(expected, PlaceMath.Judge(distance, accuracy, radiusMeters: 300));
}
