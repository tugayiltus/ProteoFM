using ProteoFM.Modules.FieldRules;

namespace ProteoFM.UnitTests;

public sealed class MeasuredUnitsTests
{
    [Theory]
    [InlineData(MeasuredUnit.Bar, MeasuredQuantity.Pressure)]
    [InlineData(MeasuredUnit.Kilopascal, MeasuredQuantity.Pressure)]
    [InlineData(MeasuredUnit.Megapascal, MeasuredQuantity.Pressure)]
    [InlineData(MeasuredUnit.PoundPerSquareInch, MeasuredQuantity.Pressure)]
    [InlineData(MeasuredUnit.Celsius, MeasuredQuantity.Temperature)]
    [InlineData(MeasuredUnit.Fahrenheit, MeasuredQuantity.Temperature)]
    [InlineData(MeasuredUnit.Kelvin, MeasuredQuantity.Temperature)]
    [InlineData(MeasuredUnit.Ph, MeasuredQuantity.Acidity)]
    public void EachUnitBelongsToOneQuantity(MeasuredUnit unit, MeasuredQuantity quantity) => Assert.Equal(
        [quantity], Enum.GetValues<MeasuredQuantity>().Where(one => MeasuredUnits.Fits(one, unit)));

    [Theory]
    [InlineData(1.9, true)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(4.1, true)]
    public void AValueAtTheLimitIsNotExceeded(double value, bool isExceeded) => Assert.Equal(
        isExceeded,
        MeasuredUnits.IsExceeded(
            new(Guid.NewGuid(), FieldStage.HandIn, FieldConditionKind.FinalMeasurement, Least: 2, Most: 4),
            (decimal)value));

    [Theory]
    [InlineData(6.10, MeasuredUnit.Bar, "6.1 bar")]
    [InlineData(-3, MeasuredUnit.Celsius, "-3 °C")]
    [InlineData(0.000001, MeasuredUnit.Megapascal, "0.000001 MPa")]
    [InlineData(1200.5, MeasuredUnit.Kilopascal, "1200.5 kPa")]
    public void AValueIsWrittenWithItsUnit(double value, MeasuredUnit unit, string written) =>
        Assert.Equal(written, MeasuredUnits.Write((decimal)value, unit));

    [Fact]
    public void EveryUnitHasASign() => Assert.All(
        Enum.GetValues<MeasuredUnit>(), unit => Assert.StartsWith("1 ", MeasuredUnits.Write(1, unit), StringComparison.Ordinal));

    [Fact]
    public void WithoutALimitNothingIsExceeded() => Assert.False(MeasuredUnits.IsExceeded(
        new(Guid.NewGuid(), FieldStage.HandIn, FieldConditionKind.FinalMeasurement), -1_000));
}
