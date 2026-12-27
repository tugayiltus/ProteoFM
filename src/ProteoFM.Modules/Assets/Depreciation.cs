using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Assets;

public enum DepreciationMethod
{
    /// <summary>The same amount each month.</summary>
    StraightLine,

    /// <summary>
    /// A share of the value that is left. As soon as equal amounts for the remaining months are higher, those count, so the
    /// schedule ends exactly at the residual value.
    /// </summary>
    DecliningBalance,
}

public enum DepreciationPeriod
{
    Month,
    Year,
}

/// <param name="Months">The planned time of use.</param>
/// <param name="Factor">For the declining balance: how many times the share of the straight line.</param>
public sealed record DepreciationPlan(
    DepreciationMethod Method, decimal Cost, decimal Residual, int Months, DateOnly StartsOn, DepreciationPeriod Period,
    decimal Factor);

/// <param name="Amount">What the asset loses in the period.</param>
/// <param name="NetValue">What is left on the last day.</param>
public sealed record DepreciationStep(int Number, DateOnly StartsOn, DateOnly EndsOn, decimal Amount, decimal NetValue);

/// <summary>The plain calculation of a planning schedule. It knows no organization and books nothing.</summary>
public static class Depreciation
{
    public const int LongestMonths = 600;
    public const decimal UsualFactor = 2;
    public const decimal LargestFactor = 10;
    private const int MonthsPerYear = 12;

    /// <summary>The value after each month, from the cost to the residual value.</summary>
    public static IReadOnlyList<decimal> Values(DepreciationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var values = new List<decimal> { plan.Cost };
        var value = plan.Cost;
        for (var month = 1; month <= plan.Months; month++)
        {
            var equal = (value - plan.Residual) / (plan.Months - month + 1);
            var loss = plan.Method == DepreciationMethod.DecliningBalance
                ? decimal.Max(equal, decimal.Min(value * plan.Factor / plan.Months, value - plan.Residual))
                : equal;
            value = month == plan.Months ? plan.Residual : value - loss;
            values.Add(PurchaseMoney.Round(value));
        }

        return values;
    }

    public static IReadOnlyList<DepreciationStep> Schedule(DepreciationPlan plan)
    {
        var values = Values(plan);
        var length = plan.Period == DepreciationPeriod.Year ? MonthsPerYear : 1;
        var steps = new List<DepreciationStep>();
        for (var first = 0; first < plan.Months; first += length)
        {
            var last = int.Min(first + length, plan.Months);
            steps.Add(new DepreciationStep(
                steps.Count + 1, plan.StartsOn.AddMonths(first), plan.StartsOn.AddMonths(last).AddDays(-1),
                values[first] - values[last], values[last]));
        }

        return steps;
    }

    /// <summary>The value on a day, counted in full months.</summary>
    public static decimal ValueOn(DepreciationPlan plan, DateOnly day) => Values(plan)[MonthsUntil(plan, day)];

    /// <summary>Full months from the start to the day, at most the planned time of use.</summary>
    public static int MonthsUntil(DepreciationPlan plan, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var months = ((day.Year - plan.StartsOn.Year) * MonthsPerYear) + day.Month - plan.StartsOn.Month;
        return int.Clamp(plan.StartsOn.AddMonths(int.Max(months, 0)) > day ? months - 1 : months, 0, plan.Months);
    }
}
