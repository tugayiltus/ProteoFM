using ProteoFM.Modules.Telemetry;

namespace ProteoFM.UnitTests;

public sealed class SampleUnitsTests
{
    [Theory]
    [InlineData(Quantity.Energy, "Wh", "kWh", 1500, 1.5)]
    [InlineData(Quantity.Energy, "GJ", "MJ", 2, 2000)]
    [InlineData(Quantity.Energy, "MJ", "kWh", 36, 10)]
    [InlineData(Quantity.Temperature, "°F", "°C", 212, 100)]
    [InlineData(Quantity.Temperature, "K", "°C", 273.15, 0)]
    [InlineData(Quantity.Temperature, "°C", "°F", 100, 212)]
    [InlineData(Quantity.Temperature, "K", "°F", 273.15, 32)]
    [InlineData(Quantity.Volume, "l", "m³", 250, 0.25)]
    [InlineData(Quantity.Pressure, "psi", "bar", 100, 6.8948)]
    [InlineData(Quantity.Duration, "min", "h", 90, 1.5)]
    public void AValueIsConvertedInsideItsQuantity(
        Quantity quantity, string from, string to, double value, double expected)
    {
        var conversion = SampleUnits.Find(quantity, from, to);

        Assert.NotNull(conversion);
        Assert.Equal((decimal)expected, conversion.Value.ForMeter((decimal)value));
    }

    [Theory]
    [InlineData(Quantity.Energy, "kWh", "kW")]
    [InlineData(Quantity.Power, "kWh", "kWh")]
    [InlineData(Quantity.Volume, "m³", "m³/h")]
    [InlineData(Quantity.Temperature, "°C", "%")]
    [InlineData(Quantity.Energy, "KWH", "kWh")]
    [InlineData(Quantity.Energy, "kWh", "rounds")]
    public void AUnitOfAnotherQuantityOrAnUnknownOneIsRefused(Quantity quantity, string from, string to) =>
        Assert.Null(SampleUnits.Find(quantity, from, to));

    [Fact]
    public void EveryUnitOfAQuantityConvertsToEveryOtherOneAndBack()
    {
        foreach (var (quantity, units) in SampleUnits.All)
        {
            Assert.NotEmpty(units);
            Assert.All(units, unit => Assert.InRange(unit.Length, 1, SampleUnits.LongestSign));
            foreach (var (from, to) in units.SelectMany(from => units, (from, to) => (from, to)))
            {
                var there = SampleUnits.Find(quantity, from, to)!.Value.Apply(10);
                Assert.Equal(10, decimal.Round(SampleUnits.Find(quantity, to, from)!.Value.Apply(there), 6));
            }
        }

        Assert.Equal(Enum.GetValues<Quantity>().Order(), SampleUnits.All.Select(row => row.Quantity).Order());
    }
}
