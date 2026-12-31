using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Costs;

/// <summary>Goods that came to a site.</summary>
/// <param name="OrderLineId">The line of the order that brought them. Null for goods from elsewhere.</param>
public readonly record struct GoodsArrival(Guid? OrderLineId, decimal Quantity, DateTimeOffset ArrivedAt);

/// <summary>The rules of the figures of a budget, without a database.</summary>
public static class BudgetMath
{
    public const int MonthsOfYear = 12;

    /// <summary>
    /// An amount for a month stays. One for the year is cut into twelve parts of whole cents that together are exactly the
    /// amount.
    /// </summary>
    public static IEnumerable<(int Month, decimal Amount)> Spread(int? month, decimal amount)
    {
        if (month is { } only)
        {
            return [(only, amount)];
        }

        return Enumerable.Range(1, MonthsOfYear)
            .Select(number => (Month: number, Amount: Until(number) - Until(number - 1)))
            .Where(part => part.Amount > 0);

        decimal Until(int number) => PurchaseMoney.Share(amount, number, MonthsOfYear);
    }

    /// <summary>
    /// What a month is expected to cost. A month that has passed costs what it cost. A later one costs its plan, or more when
    /// more is spent and ordered already.
    /// </summary>
    public static decimal Forecast(bool hasPassed, decimal planned, decimal actual, decimal open) =>
        hasPassed ? actual + open : Math.Max(planned, actual + open);

    /// <summary>
    /// How much of each order line still lies in the stores of a site. The oldest goods are used first, so what is there now
    /// came last. Goods that no order brought take their place in the row and are left out of the answer.
    /// </summary>
    public static Dictionary<Guid, decimal> Unused(decimal onHand, IEnumerable<GoodsArrival> arrivals)
    {
        ArgumentNullException.ThrowIfNull(arrivals);
        var unused = new Dictionary<Guid, decimal>();
        foreach (var arrival in arrivals.OrderByDescending(row => row.ArrivedAt))
        {
            var quantity = Math.Min(onHand, arrival.Quantity);
            if (quantity <= 0)
            {
                continue;
            }

            onHand -= quantity;
            if (arrival.OrderLineId is { } line)
            {
                unused[line] = unused.GetValueOrDefault(line) + quantity;
            }
        }

        return unused;
    }

    /// <summary>
    /// What so many works cost when each costs the average of the finished ones. Rounded once, at the end, so ten works do not
    /// carry ten times the error of one.
    /// </summary>
    public static decimal OfWorks(decimal spent, int finished, int works) => PurchaseMoney.Round(spent * works / finished);
}
