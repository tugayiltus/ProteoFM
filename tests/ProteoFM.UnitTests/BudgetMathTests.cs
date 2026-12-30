using ProteoFM.Modules.Costs;

namespace ProteoFM.UnitTests;

public sealed class BudgetMathTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(100000)]
    [InlineData(100)]
    [InlineData(0.07)]
    public void AYearIsSpreadWithoutLosingACent(decimal amount)
    {
        var months = BudgetMath.Spread(null, amount).ToList();

        Assert.Equal(amount, months.Sum(part => part.Amount));
        Assert.All(months, part => Assert.Equal(decimal.Round(part.Amount, 2), part.Amount));
        Assert.True(months.Max(part => part.Amount) - months.Min(part => part.Amount) <= 0.01m);
    }

    [Fact]
    public void AnAmountForAMonthStaysThere() => Assert.Equal([(4, 10.01m)], BudgetMath.Spread(4, 10.01m));

    [Theory]
    [InlineData(true, 100, 30, 20, 50)]
    [InlineData(false, 100, 30, 20, 100)]
    [InlineData(false, 100, 90, 20, 110)]
    public void AForecastTakesThePlanOnlyForWhatIsAhead(
        bool hasPassed, decimal planned, decimal actual, decimal open, decimal expected) =>
        Assert.Equal(expected, BudgetMath.Forecast(hasPassed, planned, actual, open));

    /// <summary>Five old pieces, ten of an order, five from another store and ten of a second order.</summary>
    [Theory]
    [InlineData(30, 10, 10)]
    [InlineData(25, 10, 10)]
    [InlineData(18, 3, 10)]
    [InlineData(12, 0, 10)]
    [InlineData(4, 0, 4)]
    [InlineData(0, 0, 0)]
    public void TheOldestGoodsAreUsedFirst(decimal onHand, decimal first, decimal second)
    {
        var (one, two) = (Guid.NewGuid(), Guid.NewGuid());

        var unused = BudgetMath.Unused(
            onHand,
            [
                new GoodsArrival(two, 10, Start.AddDays(3)), new GoodsArrival(null, 5, Start),
                new GoodsArrival(one, 10, Start.AddDays(1)), new GoodsArrival(null, 5, Start.AddDays(2)),
            ]);

        Assert.Equal((first, second), (unused.GetValueOrDefault(one), unused.GetValueOrDefault(two)));
    }

    [Fact]
    public void GoodsThatWentBackAreNotThere()
    {
        var line = Guid.NewGuid();

        Assert.Empty(BudgetMath.Unused(3, [new GoodsArrival(line, 0, Start)]));
    }

    /// <summary>Three works for 100 cost 33.33 each, and six of them still 200 and not 199.98.</summary>
    [Theory]
    [InlineData(1, 33.33)]
    [InlineData(6, 200)]
    [InlineData(0, 0)]
    public void TheAverageOfAWorkIsRoundedOnce(int works, decimal expected) =>
        Assert.Equal(expected, BudgetMath.OfWorks(100, 3, works));
}
