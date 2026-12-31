using ProteoFM.Modules.Costs;

namespace ProteoFM.UnitTests;

public sealed class BudgetMathTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Here = Guid.NewGuid();
    private static readonly Guid There = Guid.NewGuid();
    private static readonly Guid One = Guid.NewGuid();
    private static readonly Guid Two = Guid.NewGuid();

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

    /// <summary>Five old pieces, ten of an order, five from elsewhere and ten of a second order.</summary>
    [Theory]
    [InlineData(30, 10, 10)]
    [InlineData(25, 10, 10)]
    [InlineData(18, 3, 10)]
    [InlineData(12, 0, 10)]
    [InlineData(4, 0, 4)]
    [InlineData(0, 0, 0)]
    public void TheOldestGoodsAreUsedFirst(decimal onHand, decimal first, decimal second)
    {
        var unused = UnusedOf(
            [(Here, onHand)], Came(4, 10, Two), Came(1, 5), Came(2, 10, One), Came(3, 5));

        Assert.Equal((first, second), (unused.GetValueOrDefault((Here, One)), unused.GetValueOrDefault((Here, Two))));
    }

    /// <summary>The identifier decides, and not the order in which the database gives the rows.</summary>
    [Fact]
    public void GoodsOfTheSameMomentHaveOneOrder()
    {
        var old = Came(1, 10) with { MovedAt = Start };
        var ordered = Came(2, 40, One) with { MovedAt = Start };

        Assert.Equal(40, UnusedOf([(Here, 40)], old, ordered)[(Here, One)]);
        Assert.Equal(40, UnusedOf([(Here, 40)], ordered, old)[(Here, One)]);
    }

    [Fact]
    public void GoodsThatWentBackAreNotThere() => Assert.Empty(UnusedOf([(Here, 3)], Came(1, 0, One)));

    /// <summary>Ten old pieces and four of the order are used. The site gives twenty of the other 36 away.</summary>
    [Fact]
    public void GoodsKeepTheirOrderOnTheWayToAnotherSite()
    {
        var unused = UnusedOf(
            [(Here, 16), (There, 25)],
            Came(1, 10), Came(2, 40, One), Came(3, 5) with { FacilityId = There }, Used(4, 14), Moved(5, Here, There, 20));

        Assert.Equal((16m, 20m), (unused[(Here, One)], unused[(There, One)]));
    }

    [Fact]
    public void ASiteGivesItsOldestGoodsAway()
    {
        var unused = UnusedOf(
            [(Here, 15), (There, 10)], Came(1, 5), Came(2, 10, One), Came(3, 10, Two), Moved(4, Here, There, 10));

        Assert.Equal((5m, 10m, 5m), (unused[(Here, One)], unused[(Here, Two)], unused[(There, One)]));
    }

    /// <summary>What work brings back was used here, so it is not one of the pieces that the other site has.</summary>
    [Fact]
    public void WhatComesBackFromWorkIsNotWhatWasGivenAway()
    {
        var unused = UnusedOf(
            [(Here, 4), (There, 6)], Came(1, 4, One), Came(2, 6, Two), Used(3, 4), Moved(4, Here, There, 6), Used(5, -4));

        Assert.Equal((4m, 6m), (unused[(Here, One)], unused[(There, Two)]));
        Assert.Equal(2, unused.Count);
    }

    /// <summary>Goods go on to a third site and in part home again. Together they stay what the order brought.</summary>
    [Fact]
    public void NoTransferChangesTheSum()
    {
        var third = Guid.NewGuid();
        var unused = UnusedOf(
            [(Here, 13), (There, 5), (third, 12)],
            Came(1, 30, One), Moved(2, Here, There, 25), Moved(3, There, third, 20), Moved(4, third, Here, 8));

        Assert.Equal((13m, 5m, 12m), (unused[(Here, One)], unused[(There, One)], unused[(third, One)]));
    }

    /// <summary>Ten of forty went back to the vendor after all forty had been at the other site and home again.</summary>
    [Fact]
    public void AReturnToTheVendorAfterATransferLeavesTheRestOfTheOrder()
    {
        var unused = UnusedOf([(Here, 30)], Came(1, 30, One), Moved(2, Here, There, 40), Moved(3, There, Here, 40));

        Assert.Equal(30, unused[(Here, One)]);
    }

    /// <summary>Three works for 100 cost 33.33 each, and six of them still 200 and not 199.98.</summary>
    [Theory]
    [InlineData(1, 33.33)]
    [InlineData(6, 200)]
    [InlineData(0, 0)]
    public void TheAverageOfAWorkIsRoundedOnce(int works, decimal expected) =>
        Assert.Equal(expected, BudgetMath.OfWorks(100, 3, works));

    private static Dictionary<(Guid FacilityId, Guid OrderLineId), decimal> UnusedOf(
        (Guid Site, decimal Quantity)[] onHand, params GoodsMovement[] movements) =>
        BudgetMath.Unused(onHand.ToDictionary(row => row.Site, row => row.Quantity), movements);

    /// <summary>The number of a movement is its identifier and its day.</summary>
    private static GoodsMovement Came(int number, decimal quantity, Guid? line = null) =>
        new(IdOf(number), Start.AddDays(number), Here, quantity, IsArrival: true, line);

    private static GoodsMovement Used(int number, decimal quantity) =>
        new(IdOf(number), Start.AddDays(number), Here, -quantity, IsArrival: false);

    private static GoodsMovement Moved(int number, Guid from, Guid to, decimal quantity) =>
        new(IdOf(number), Start.AddDays(number), to, quantity, IsArrival: true, FromFacilityId: from);

    private static Guid IdOf(int number) => new(number, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
}
