using ProteoFM.Modules.Parts;

namespace ProteoFM.UnitTests;

public sealed class StockRulesTests
{
    [Theory]
    [InlineData(PartUnit.Piece, false)]
    [InlineData(PartUnit.Pair, false)]
    [InlineData(PartUnit.Set, false)]
    [InlineData(PartUnit.Box, false)]
    [InlineData(PartUnit.Roll, false)]
    [InlineData(PartUnit.Meter, true)]
    [InlineData(PartUnit.SquareMeter, true)]
    [InlineData(PartUnit.Liter, true)]
    [InlineData(PartUnit.Kilogram, true)]
    public void AUnitSaysWhetherItCanBeDivided(PartUnit unit, bool expected) =>
        Assert.Equal(expected, StockRules.AllowsFractions(unit));

    [Fact]
    public void EveryUnitIsNamedAbove() => Assert.Equal(9, Enum.GetValues<PartUnit>().Length);

    /// <summary>An order fills up to the target, and only below the reorder point.</summary>
    [Theory]
    [InlineData("5", "5", "20", null)]
    [InlineData("4", "5", "20", "16")]
    [InlineData("4.5", "5", "20", "15.5")]
    [InlineData("0", "5", "20", "20")]
    [InlineData("0", null, "20", null)]
    [InlineData("0", "5", null, null)]
    [InlineData("0", "0", "20", null)]
    [InlineData("25", "30", "20", null)]
    public void AnOrderIsDueBelowTheReorderPoint(string available, string? point, string? target, string? expected) =>
        Assert.Equal(Read(expected), StockRules.ProposedQuantity(Read(available)!.Value, Read(point), Read(target)));

    private static decimal? Read(string? number) =>
        number is null ? null : decimal.Parse(number, System.Globalization.CultureInfo.InvariantCulture);
}
