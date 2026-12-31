using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Costs;

/// <summary>A change of what one part has at a site. The other shelves of the same site do not count.</summary>
/// <param name="Id">Decides between movements of the same moment.</param>
/// <param name="Quantity">What the site gains. Negative when something leaves it.</param>
/// <param name="IsArrival">The goods are new at the site. What comes back from work was there before.</param>
/// <param name="OrderLineId">The line of the order that brought them. Null for goods from elsewhere.</param>
/// <param name="FromFacilityId">The site that gave them. It loses what this one gains.</param>
public readonly record struct GoodsMovement(
    Guid Id, DateTimeOffset MovedAt, Guid FacilityId, decimal Quantity, bool IsArrival, Guid? OrderLineId = null,
    Guid? FromFacilityId = null);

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
    /// How much of each order line still lies at each site. The oldest goods are used and given away first, so what is there
    /// now came last. Goods keep their order line on the way to another site. Goods that no order brought take their place in
    /// the row and are left out of the answer.
    /// </summary>
    /// <param name="onHand">What each site has now.</param>
    /// <param name="movements">
    /// All arrivals of the part at all sites. When a site gave some to another one, everything else that changed its quantity
    /// too.
    /// </param>
    public static Dictionary<(Guid FacilityId, Guid OrderLineId), decimal> Unused(
        IReadOnlyDictionary<Guid, decimal> onHand, IEnumerable<GoodsMovement> movements)
    {
        ArgumentNullException.ThrowIfNull(onHand);
        ArgumentNullException.ThrowIfNull(movements);
        var sites = new Dictionary<Guid, SiteGoods>();
        foreach (var movement in movements.OrderBy(row => row.MovedAt).ThenBy(row => row.Id))
        {
            var site = At(movement.FacilityId);
            if (movement.FromFacilityId is { } giver)
            {
                At(giver).Give(movement.Quantity).ForEach(site.Add);
            }
            else if (movement.IsArrival)
            {
                site.Add(new Goods(movement.OrderLineId, movement.Quantity));
            }
            else
            {
                site.Change(movement.Quantity);
            }
        }

        var unused = new Dictionary<(Guid FacilityId, Guid OrderLineId), decimal>();
        foreach (var (facilityId, quantity) in onHand)
        {
            foreach (var goods in At(facilityId).Newest(quantity))
            {
                if (goods.OrderLineId is { } line)
                {
                    unused[(facilityId, line)] = unused.GetValueOrDefault((facilityId, line)) + goods.Quantity;
                }
            }
        }

        return unused;

        SiteGoods At(Guid facilityId)
        {
            if (!sites.TryGetValue(facilityId, out var found))
            {
                sites[facilityId] = found = new SiteGoods();
            }

            return found;
        }
    }

    /// <summary>
    /// What so many works cost when each costs the average of the finished ones. Rounded once, at the end, so ten works do not
    /// carry ten times the error of one.
    /// </summary>
    public static decimal OfWorks(decimal spent, int finished, int works) => PurchaseMoney.Round(spent * works / finished);

    private readonly record struct Goods(Guid? OrderLineId, decimal Quantity);

    /// <summary>What came to a site and was not given to another one, the oldest first, also when it is used already.</summary>
    private sealed class SiteGoods
    {
        private readonly List<Goods> came = [];
        private decimal onHand;

        public void Add(Goods goods)
        {
            came.Add(goods);
            onHand += goods.Quantity;
        }

        public void Change(decimal quantity) => onHand += quantity;

        /// <summary>Takes the oldest goods that are not used yet out of the row, so nobody counts them here again.</summary>
        public List<Goods> Give(decimal quantity)
        {
            var used = Math.Max(came.Sum(goods => goods.Quantity) - onHand, 0);
            onHand -= quantity;
            var given = new List<Goods>();
            for (var index = 0; index < came.Count && quantity > 0; index++)
            {
                var goods = came[index];
                var usedHere = Math.Min(used, goods.Quantity);
                used -= usedHere;
                var taken = Math.Min(goods.Quantity - usedHere, quantity);
                if (taken > 0)
                {
                    quantity -= taken;
                    came[index] = goods with { Quantity = goods.Quantity - taken };
                    given.Add(goods with { Quantity = taken });
                }
            }

            // Goods that went back to the vendor later are not in the row. They stand for nothing that is still ordered.
            if (quantity > 0)
            {
                given.Insert(0, new Goods(OrderLineId: null, quantity));
            }

            return given;
        }

        public IEnumerable<Goods> Newest(decimal quantity)
        {
            for (var index = came.Count - 1; index >= 0 && quantity > 0; index--)
            {
                var there = Math.Min(quantity, came[index].Quantity);
                quantity -= there;
                if (there > 0)
                {
                    yield return came[index] with { Quantity = there };
                }
            }
        }
    }
}
