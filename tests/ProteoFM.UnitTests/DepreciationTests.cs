using ProteoFM.Modules.Assets;

namespace ProteoFM.UnitTests;

/// <summary>The planning schedule of an asset (ADR-0068). It ends exactly at the residual value.</summary>
public sealed class DepreciationTests
{
    private static readonly DateOnly Start = new(2026, 1, 31);

    [Fact]
    public void EqualAmountsEndAtTheResidualValue()
    {
        var steps = Depreciation.Schedule(Plan(DepreciationMethod.StraightLine, 1000, 100, 36, DepreciationPeriod.Year));

        Assert.Equal([300m, 300m, 300m], steps.Select(step => step.Amount));
        Assert.Equal([700m, 400m, 100m], steps.Select(step => step.NetValue));
        Assert.Equal((Start, new DateOnly(2027, 1, 30)), (steps[0].StartsOn, steps[0].EndsOn));
    }

    [Theory]
    [InlineData(DepreciationMethod.StraightLine, 7)]
    [InlineData(DepreciationMethod.DecliningBalance, 7)]
    [InlineData(DepreciationMethod.DecliningBalance, 1)]
    [InlineData(DepreciationMethod.StraightLine, 600)]
    public void RoundingLosesNothing(DepreciationMethod method, int months)
    {
        var steps = Depreciation.Schedule(Plan(method, 100, 0.01m, months, DepreciationPeriod.Month));

        Assert.Equal(months, steps.Count);
        Assert.Equal(99.99m, steps.Sum(step => step.Amount));
        Assert.Equal(0.01m, steps[^1].NetValue);
        Assert.All(steps, step => Assert.True(step.Amount >= 0));
    }

    /// <summary>The first month loses a double share. The amounts never rise, and never go below the residual value.</summary>
    [Fact]
    public void TheDecliningBalanceLosesMostAtFirst()
    {
        var steps = Depreciation.Schedule(Plan(DepreciationMethod.DecliningBalance, 1200, 0, 12, DepreciationPeriod.Month));

        Assert.Equal(200, steps[0].Amount);
        Assert.Equal(166.67m, steps[1].Amount);
        Assert.Equal(0, steps[^1].NetValue);
        Assert.All(steps.Zip(steps.Skip(1)), pair => Assert.True(pair.First.Amount >= pair.Second.Amount - 0.01m));
    }

    [Fact]
    public void AHighResidualValueStopsTheDecliningBalance()
    {
        var steps = Depreciation.Schedule(Plan(DepreciationMethod.DecliningBalance, 1000, 900, 10, DepreciationPeriod.Month));

        Assert.Equal((100m, 900m), (steps[0].Amount, steps[0].NetValue));
        Assert.All(steps.Skip(1), step => Assert.Equal((0m, 900m), (step.Amount, step.NetValue)));
    }

    /// <summary>Only full months count, and a month that is shorter than the first day ends with its last day.</summary>
    [Theory]
    [InlineData("2025-12-31", 0)]
    [InlineData("2026-01-31", 0)]
    [InlineData("2026-02-27", 0)]
    [InlineData("2026-02-28", 1)]
    [InlineData("2026-03-30", 1)]
    [InlineData("2026-03-31", 2)]
    [InlineData("2099-01-01", 12)]
    public void AValueCountsFullMonths(string day, int months)
    {
        var plan = Plan(DepreciationMethod.StraightLine, 1200, 0, 12, DepreciationPeriod.Month);

        Assert.Equal(months, Depreciation.MonthsUntil(plan, DateOnly.ParseExact(day, "yyyy-MM-dd")));
        Assert.Equal(1200 - (100 * months), Depreciation.ValueOn(plan, DateOnly.ParseExact(day, "yyyy-MM-dd")));
    }

    private static DepreciationPlan Plan(
        DepreciationMethod method, decimal cost, decimal residual, int months, DepreciationPeriod period) =>
        new(method, cost, residual, months, Start, period, Depreciation.UsualFactor);
}
