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

    [Fact]
    public void WithoutALimitNothingIsExceeded() => Assert.False(MeasuredUnits.IsExceeded(
        new(Guid.NewGuid(), FieldStage.HandIn, FieldConditionKind.FinalMeasurement), -1_000));
}
