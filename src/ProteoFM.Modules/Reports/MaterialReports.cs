using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// The reports about stock, purchases and costs. Costs come only from <see cref="CostReader"/>, so labour that a person may
/// not see is missing here in the same way as in the list of costs.
/// </summary>
public sealed class MaterialReports(
    ProteoDbContext context, StockQueries stock, StockReader stores, CostReader costs, WorkOrderReader works,
    AssetReader assets)
{
    /// <summary>Each comparison is a question of its own to the database.</summary>
    internal const int MostComparisons = 500;

    private const int OffersToCompare = 2;

    internal async Task<List<ReportFact>> BalanceAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var sites = question.Sites;
        // The database adds up first. A join on the groups themselves cannot be translated.
        var sums =
            from balance in stock.Balances(ViewOf(question), new StockFilter())
            where sites.Contains(balance.FacilityId)
            group balance.OnHand by new { balance.PartId, balance.WarehouseId, balance.FacilityId } into store
            select new { store.Key.PartId, store.Key.WarehouseId, store.Key.FacilityId, OnHand = store.Sum() };
        var rows = await (
            from store in sums
            join part in context.Parts on store.PartId equals part.Id
            join warehouse in context.Warehouses on store.WarehouseId equals warehouse.Id
            orderby part.Sku, warehouse.Id
            select new
            {
                part.Id,
                part.Sku,
                part.Name,
                part.Unit,
                Store = warehouse.Name,
                store.WarehouseId,
                store.FacilityId,
                store.OnHand,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => PartOf(row.Id, row.Sku, row.Name, row.Unit, row.FacilityId, null, row.OnHand) with
        {
            Kind = new ReportKind($"Warehouse.{row.WarehouseId}", row.Store),
        });
    }

    /// <summary>
    /// The parts of which a site has less than the smallest stock. A site that never had a part does not miss it.
    /// </summary>
    internal async Task<List<ReportFact>> CriticalAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var sites = question.Sites;
        var sums =
            from balance in stores.Balances(ViewOf(question).Stock)
            where sites.Contains(balance.FacilityId)
            group balance.OnHand by new { balance.PartId, balance.FacilityId } into site
            select new { site.Key.PartId, site.Key.FacilityId, OnHand = site.Sum() };
        var rows = await (
            from site in sums
            join part in context.Parts on site.PartId equals part.Id
            where part.IsActive && site.OnHand < part.MinimumStock
            orderby part.Sku, site.FacilityId
            select new { part.Id, part.Sku, part.Name, site.FacilityId })
            .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(row.Id, $"{row.Sku} {row.Name}", row.FacilityId, null, 1));
    }

    /// <summary>
    /// The days since a store last gave out a part that lies in it. Without an issue the wait began with the first movement.
    /// </summary>
    internal async Task<List<ReportFact>> SlowAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (sites, view) = (question.Sites, ViewOf(question));
        var movements = stock.Movements(view, new MovementFilter());
        var rows = await (
            from part in context.Parts
            from store in stores.Warehouses(view.Stock)
            where sites.Contains(store.FacilityId) && context.StockBalances.Any(row =>
                row.PartId == part.Id && row.WarehouseId == store.Id && row.OnHand > 0)
            orderby part.Sku, store.Id
            select new
            {
                part.Id,
                part.Sku,
                part.Name,
                StoreId = store.Id,
                Store = store.Name,
                store.FacilityId,
                Issued = movements.Where(row => row.PartId == part.Id && row.WarehouseId == store.Id
                    && row.Kind == StockMovementKind.Issue).Max(row => (DateTimeOffset?)row.MovedAt),
                Began = movements.Where(row => row.PartId == part.Id && row.WarehouseId == store.Id)
                    .Min(row => (DateTimeOffset?)row.MovedAt),
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, $"{row.Sku} {row.Name}", row.FacilityId, null,
            (row.Issued ?? row.Began) is { } last
                ? question.TodayAt(row.FacilityId).DayNumber - question.DayAt(row.FacilityId, last).DayNumber
                : null)
        {
            Kind = new ReportKind($"Warehouse.{row.StoreId}", row.Store),
        });
    }

    /// <summary>What work took minus what it brought back. The row opens the work.</summary>
    internal async Task<List<ReportFact>> ConsumedAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (sites, assetId, teamId, view) = (question.Sites, question.AssetId, question.TeamId, ViewOf(question));
        var known = works.VisibleOrNone(question.Grants, question.UserId);
        var rows = await (
            from movement in stock.Movements(
                view, new MovementFilter(From: question.Earliest, Until: question.Latest))
            join part in context.Parts on movement.PartId equals part.Id
            join work in known on movement.WorkOrderId equals work.Id
            where sites.Contains(movement.FacilityId)
                && (movement.Kind == StockMovementKind.Issue || movement.Kind == StockMovementKind.Return)
                && (assetId == null || work.AssetId == assetId) && (teamId == null || work.TeamId == teamId)
            orderby movement.Id
            select new
            {
                WorkId = work.Id,
                part.Sku,
                part.Name,
                part.Unit,
                movement.FacilityId,
                movement.Kind,
                movement.Quantity,
                movement.MovedAt,
                work.AssetId,
                work.TeamId,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => PartOf(
            row.WorkId, row.Sku, row.Name, row.Unit, row.FacilityId,
            question.DayAt(row.FacilityId, row.MovedAt), -row.Quantity) with
        {
            AssetId = row.AssetId,
            TeamId = row.TeamId,
            Kind = ReportKind.Of(row.Kind),
        });
    }

    internal async Task<List<ReportFact>> CountedAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var sites = question.Sites;
        var rows = await (
            from movement in stock.Movements(
                ViewOf(question),
                new MovementFilter(Kind: StockMovementKind.Count, From: question.Earliest, Until: question.Latest))
            join part in context.Parts on movement.PartId equals part.Id
            join warehouse in context.Warehouses on movement.WarehouseId equals warehouse.Id
            where sites.Contains(movement.FacilityId)
            orderby movement.Id
            select new
            {
                part.Id,
                part.Sku,
                part.Name,
                part.Unit,
                movement.FacilityId,
                movement.Quantity,
                movement.MovedAt,
                movement.WarehouseId,
                Store = warehouse.Name,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => PartOf(
            row.Id, row.Sku, row.Name, row.Unit, row.FacilityId, question.DayAt(row.FacilityId, row.MovedAt),
            row.Quantity) with
        {
            Kind = new ReportKind($"Warehouse.{row.WarehouseId}", row.Store),
        });
    }

    internal async Task<List<ReportFact>> PendingAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var sites = question.Sites;
        var rows = await (
            from order in context.OrdersFor(new PurchaseView(question.Grants, question.UserId))
            join line in context.CurrentLines() on order.Id equals line.OrderId
            where sites.Contains(order.FacilityId) && order.SentVersion != null
                && order.State != PurchaseOrderState.Closed && order.State != PurchaseOrderState.Received
            orderby line.Id
            select new
            {
                order.Id,
                order.Year,
                order.Sequence,
                order.FacilityId,
                order.State,
                LineId = line.Id,
                line.Sku,
                line.PartName,
                line.Unit,
                line.Quantity,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync(rows.ConvertAll(row => row.LineId), cancellationToken);
        return
        [
            .. rows.Select(row => (Row: row, Left: row.Quantity - received.GetValueOrDefault(row.LineId)))
                .Where(one => one.Left > 0)
                .Select(one => new ReportFact(
                    one.Row.Id, $"{OrderName(one.Row.Year, one.Row.Sequence)} {one.Row.Sku} {one.Row.PartName}",
                    one.Row.FacilityId, null, one.Left)
                {
                    PartUnit = one.Row.Unit,
                    Unit = one.Row.Unit.ToString(),
                    Kind = ReportKind.Of(one.Row.State),
                }),
        ];
    }

    /// <summary>From the approval of the version that was delivered first until its first receipt.</summary>
    internal async Task<List<ReportFact>> DeliveryAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (sites, start, until) = (question.Sites, question.Earliest, question.Latest);
        var receipts = context.PurchaseReceipts.Where(row => row.Kind == PurchaseReceiptKind.Receipt);
        var rows = await (
            from order in context.OrdersFor(new PurchaseView(question.Grants, question.UserId))
            join receipt in receipts on order.Id equals receipt.OrderId
            join version in context.PurchaseOrderVersions
                on new { receipt.OrderId, Number = receipt.VersionNumber } equals new { version.OrderId, version.Number }
            join vendor in context.Vendors on order.VendorId equals vendor.Id
            where sites.Contains(order.FacilityId) && receipt.RecordedAt >= start && receipt.RecordedAt < until
                && version.Decision == PurchaseDecision.Approved && version.DecidedAt != null
                && !receipts.Any(other => other.OrderId == order.Id && other.RecordedAt < receipt.RecordedAt)
            orderby receipt.Id
            select new
            {
                order.Id,
                order.Year,
                order.Sequence,
                order.FacilityId,
                order.VendorId,
                Vendor = vendor.Name,
                version.DecidedAt,
                receipt.RecordedAt,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, OrderName(row.Year, row.Sequence), row.FacilityId, question.DayAt(row.FacilityId, row.RecordedAt),
            (decimal)(row.RecordedAt - row.DecidedAt!.Value).TotalDays)
        {
            Kind = new ReportKind($"Vendor.{row.VendorId}", row.Vendor),
        });
    }

    /// <summary>The distance between the highest and the lowest price of one unit, only between offers that can be chosen.</summary>
    internal async Task<List<ReportFact>> OffersAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var today = (await context.FindOrganizationZoneAsync(cancellationToken)).DayOf(question.Now);
        var parts = await (
            from part in context.Parts
            where part.IsActive && context.QuoteLines.Any(line => line.PartId == part.Id && context.SupplierOffers.Any(
                offer => offer.Id == line.OfferId && offer.WithdrawnAt == null
                    && offer.ValidFrom <= today && offer.ValidUntil >= today))
            orderby part.Sku
            select new { part.Id, part.Sku, part.Name }).Take(MostComparisons + 1).ToListAsync(cancellationToken);
        if (parts.Count * question.Sites.Length > MostComparisons)
        {
            throw ReportLimits.TooLarge();
        }

        var facts = new List<ReportFact>();
        foreach (var facilityId in question.Sites)
        {
            foreach (var part in parts)
            {
                var comparison = await context.CompareAsync(facilityId, part.Id, 1, today, cancellationToken);
                facts.AddRange(comparison.Offers.Where(offer => offer.Obstacle is null).GroupBy(offer => offer.Currency)
                    .Where(group => group.Count() >= OffersToCompare)
                    .Select(group => new ReportFact(
                        part.Id, $"{part.Sku} {part.Name}", facilityId, null,
                        group.Max(offer => offer.UnitPrice) - group.Min(offer => offer.UnitPrice))
                    {
                        Unit = group.Key,
                    }));
            }
        }

        return facts;
    }

    /// <summary>The net cost of each piece of work in the days, for the average of all of them.</summary>
    internal async Task<List<ReportFact>> CostPerWorkAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (sites, assetId, teamId) = (question.Sites, question.AssetId, question.TeamId);
        var lines = costs.Find(
            question.Grants, question.UserId, new CostFilter(Period: new WorkPeriod(question.From, question.To)));
        var sums =
            from line in lines.Shown
            where line.WorkOrderId != null && sites.Contains(line.FacilityId)
            group line.Amount by new { line.WorkOrderId, line.Currency, line.FacilityId } into sum
            select new { sum.Key.WorkOrderId, sum.Key.Currency, sum.Key.FacilityId, Amount = sum.Sum() };
        var rows = await (
            from sum in sums
            join work in context.WorkOrders on sum.WorkOrderId equals work.Id
            where (assetId == null || work.AssetId == assetId) && (teamId == null || work.TeamId == teamId)
            orderby work.Id, sum.Currency
            select new
            {
                work.Id,
                work.Year,
                work.Sequence,
                work.Title,
                work.AssetId,
                work.TeamId,
                sum.FacilityId,
                sum.Currency,
                sum.Amount,
                HasMore = lines.LeftOut.Any(line => line.WorkOrderId == work.Id),
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, string.Create(CultureInfo.InvariantCulture, $"{row.Year}-{row.Sequence:D5} {row.Title}"),
            row.FacilityId, null, row.Amount)
        {
            AssetId = row.AssetId,
            TeamId = row.TeamId,
            Unit = row.Currency,
            IsPartial = row.HasMore,
        });
    }

    /// <summary>
    /// The budgets that touch the days, each with all costs of its own time. When labour is hidden from the person, the
    /// difference is not known, as in the list of the budgets.
    /// </summary>
    internal async Task<List<ReportFact>> BudgetAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (sites, start, end) = (question.Sites, question.From, question.To);
        var lines = costs.Visible(question.Grants, question.UserId);
        var rows = await (
            from budget in context.Budgets
            join version in context.BudgetVersions on budget.Id equals version.BudgetId
            join department in context.Departments on budget.DepartmentId equals department.Id
            where sites.Contains(budget.FacilityId) && budget.StartsOn <= end && budget.EndsOn >= start
                && !context.BudgetVersions.Any(later => later.BudgetId == budget.Id && later.Number > version.Number)
            orderby budget.Id
            select new
            {
                budget.Id,
                budget.FacilityId,
                budget.DepartmentId,
                budget.Currency,
                version.Amount,
                Department = department.Name,
                Spent = lines.Shown.Where(line => line.FacilityId == budget.FacilityId
                    && line.DepartmentId == budget.DepartmentId && line.Currency == budget.Currency
                    && line.CostOn >= budget.StartsOn && line.CostOn <= budget.EndsOn).Sum(line => line.Amount),
                HasMore = lines.LeftOut.Any(line => line.FacilityId == budget.FacilityId
                    && line.DepartmentId == budget.DepartmentId && line.Currency == budget.Currency
                    && line.CostOn >= budget.StartsOn && line.CostOn <= budget.EndsOn),
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, row.Department, row.FacilityId, null, row.HasMore ? null : row.Spent - row.Amount)
        {
            Unit = row.Currency,
            Kind = new ReportKind($"Department.{row.DepartmentId}", row.Department),
            IsPartial = row.HasMore,
        });
    }

    /// <summary>What an asset cost since it was bought: the purchase, and every line of cost with returns taken off.</summary>
    internal async Task<List<ReportFact>> LifetimeAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (sites, assetId) = (question.Sites, question.AssetId);
        var lines = costs.Visible(question.Grants, question.UserId);
        var seen = assets.Within(question.Scope).Where(row =>
            row.SampleSetId == null && (assetId == null || row.Id == assetId));
        var bought = await (
            from asset in seen
            join one in context.AssetEvents on asset.Id equals one.AssetId
            where one.Kind == AssetEventKind.Purchase && one.Amount != null && sites.Contains(one.FacilityId)
            orderby one.Id
            select new { asset.Id, asset.Code, asset.Name, asset.FacilityId, Amount = one.Amount!.Value, one.Currency })
            .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        var sums =
            from line in lines.Shown
            where line.AssetId != null
            group line.Amount by new { line.AssetId, line.Kind, line.Currency } into sum
            select new { sum.Key.AssetId, sum.Key.Kind, sum.Key.Currency, Amount = sum.Sum() };
        var spent = await (
            from sum in sums
            join asset in seen on sum.AssetId equals asset.Id
            orderby asset.Id, sum.Kind, sum.Currency
            select new
            {
                asset.Id,
                asset.Code,
                asset.Name,
                asset.FacilityId,
                sum.Kind,
                sum.Currency,
                sum.Amount,
                HasMore = lines.LeftOut.Any(line => line.AssetId == asset.Id),
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return
        [
            .. bought.Select(row => new ReportFact(row.Id, $"{row.Code} {row.Name}", row.FacilityId, null, row.Amount)
            {
                AssetId = row.Id,
                Unit = row.Currency,
                Kind = ReportKind.Of(AssetEventKind.Purchase),
            }),
            .. spent.Select(row => new ReportFact(row.Id, $"{row.Code} {row.Name}", row.FacilityId, null, row.Amount)
            {
                AssetId = row.Id,
                Unit = row.Currency,
                Kind = ReportKind.Of(row.Kind),
                IsPartial = row.HasMore,
            }),
        ];
    }

    private static StockView ViewOf(ReportQuestion question) => StockView.Of(question.Grants, question.UserId);

    private static string OrderName(int year, int sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"PO-{year}-{sequence:D5}");

    private static ReportFact PartOf(
        Guid id, string sku, string name, PartUnit unit, Guid facilityId, DateOnly? on, decimal quantity) =>
        new(id, $"{sku} {name}", facilityId, on, quantity) { PartUnit = unit, Unit = unit.ToString() };
}
