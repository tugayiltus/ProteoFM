using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// The views about parts and whoever delivered them (ADR-0078). No batch leads from a delivery to the work that used it, so
/// the relation is always called uncertain. Nothing here ranks, warns about or blocks a vendor.
/// </summary>
public sealed class OperationSupplyViews(
    ProteoDbContext context, StockQueries stock, WorkOrderReader works, OperationFaults kinds, OperationAssetViews assets)
{
    private const int MinutesInHour = 60;
    private const int RateDigits = 4;

    /// <summary>
    /// What was paid for a part, how much of it was used and which faults needed it, month by month. Use and faults belong to
    /// the part and not to one vendor, so vendors of the same part show the same numbers there.
    /// </summary>
    internal async Task<OperationSheet> SuppliersAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var purchases = new PurchaseView(question.Grants, question.UserId);
        var deliveries = await ReadDeliveriesAsync(question, purchases, cancellationToken);
        var uses = await ReadUsesAsync(question, cancellationToken);
        var partIds = deliveries.Select(row => row.PartId).Concat(uses.Select(row => row.PartId)).Distinct().ToArray();
        var parts = await ReadPartsAsync(partIds, cancellationToken);
        var vendors = await ReadVendorsAsync(question, purchases, partIds, cancellationToken);
        var faults = await ReadFaultsAsync(question, uses, cancellationToken);
        var delivered = deliveries.ToLookup(row => (row.SiteId, row.PartId, MonthOf(question, row.SiteId, row.At)));
        var used = uses.ToLookup(row => (row.SiteId, row.PartId, MonthOf(question, row.SiteId, row.At)));

        OperationLine LineOf(Guid siteId, Guid partId, DateOnly month, VendorName? vendor)
        {
            var (site, part) = (question.Sites[siteId], parts[partId]);
            var ofVendor = delivered[(siteId, partId, month)].Where(row => row.VendorId == vendor?.Id).ToList();
            var ofPart = used[(siteId, partId, month)].ToList();
            var noVendor = SeesPurchases(purchases, siteId) ? OperationGap.NoPurchase : OperationGap.NoRight;
            return new OperationLine(
                string.Create(CultureInfo.InvariantCulture, $"{siteId}|{partId}|{vendor?.Id}|{month:yyyy-MM}"),
                new Dictionary<OperationColumnId, OperationFigure>
                {
                    [OperationColumnId.Site] = OperationFigure.Of(site.Name),
                    [OperationColumnId.Vendor] = vendor is null
                        ? OperationFigure.Missing(noVendor)
                        : OperationFigure.Of(vendor.Name),
                    [OperationColumnId.Part] = OperationFigure.Of(part.Name),
                    [OperationColumnId.Unit] = OperationFigure.Of(part.Unit),
                    [OperationColumnId.Month] = OperationFigure.Of(month),
                    [OperationColumnId.Received] = vendor is null
                        ? OperationFigure.Missing(noVendor)
                        : OperationFigure.Number(ofVendor.Sum(row => row.Quantity)),
                    [OperationColumnId.UnitPrice] = MoneyOf(ofVendor, purchases.SeesMoney(siteId), PriceOf),
                    [OperationColumnId.PaidAmount] = MoneyOf(ofVendor, purchases.SeesMoney(siteId), AmountOf),
                    [OperationColumnId.Used] = OperationFigure.Number(ofPart.Sum(row => row.Quantity)),
                    [OperationColumnId.Faults] = FaultsOf(ofPart),
                    [OperationColumnId.SupplierLink] = vendor is null
                        ? OperationFigure.Missing(noVendor)
                        : OperationFigure.Of(OperationTerm.LinkUncertain),
                });
        }

        OperationFigure FaultsOf(List<PartUse> rows) =>
            OperationFigure.Count(WorksOf(rows).Select(work => work.Key).Where(faults.Contains));

        var shown = deliveries.FindAll(row => purchases.SeesMoney(row.SiteId));
        return new OperationSheet(
            delivered.Select(group => group.Key).Union(used.Select(group => group.Key))
                .SelectMany(key => vendors[(key.SiteId, key.PartId)].Select(vendor => (VendorName?)vendor).DefaultIfEmpty()
                    .Select(vendor => (Key: key, Vendor: vendor)))
                .OrderBy(row => question.Sites[row.Key.SiteId].Name, question.Names).ThenBy(row => row.Key.SiteId)
                .ThenBy(row => parts[row.Key.PartId].Name, question.Names).ThenBy(row => row.Key.PartId)
                .ThenBy(row => row.Vendor?.Name, question.Names).ThenBy(row => row.Vendor?.Id).ThenBy(row => row.Key.Item3)
                .Select(row => LineOf(row.Key.SiteId, row.Key.PartId, row.Key.Item3, row.Vendor))
                .Take(ReportLimits.MostRows + 1).ToList().Whole(),
            new OperationLine(string.Empty, new Dictionary<OperationColumnId, OperationFigure>
            {
                [OperationColumnId.Received] = OperationFigure.Missing(OperationGap.NotComparable),
                [OperationColumnId.UnitPrice] = OperationFigure.Missing(OperationGap.NotComparable),
                [OperationColumnId.Used] = OperationFigure.Missing(OperationGap.NotComparable),
                [OperationColumnId.PaidAmount] = MoneyOf(
                    shown, question.SiteIds.Any(purchases.SeesMoney), AmountOf, isPart: shown.Count < deliveries.Count),
                [OperationColumnId.Faults] = FaultsOf(uses),
            }));
    }

    /// <summary>
    /// How fast equal assets use up the same part. The use stands against the hours that the assets ran, so an asset that runs
    /// more is not taken for a worse one.
    /// </summary>
    internal async Task<OperationSheet> EqualAssetsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var purchases = new PurchaseView(question.Grants, question.UserId);
        var found = await assets.ReadInUseAsync(question, cancellationToken);
        var running = await assets.ReadRunningAsync(question, found, cancellationToken);
        var uses = await ReadUsesAsync(question, cancellationToken);
        var ofWork = await ReadAssetsOfWorksAsync(question, uses, cancellationToken);
        var ofAsset = uses.Where(row => row.WorkId is { } work && ofWork.ContainsKey(work))
            .ToLookup(row => ofWork[row.WorkId!.Value]);
        var partIds = ofAsset.SelectMany(group => group).Select(row => row.PartId).Distinct().ToArray();
        var parts = await ReadPartsAsync(partIds, cancellationToken);
        var vendors = await ReadVendorsAsync(question, purchases, partIds, cancellationToken);
        var categoryIds = found.Select(asset => asset.CategoryId).Distinct().ToList();
        var categories = await context.AssetCategories.Where(row => categoryIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var rows = found.GroupBy(EqualTo).SelectMany(group =>
        {
            List<Asset> equal = [.. group];
            return equal.SelectMany(asset => ofAsset[asset.Id]).GroupBy(use => use.PartId).Select(part => new EqualUse(
                group.Key, NameOf(equal[0], categories[group.Key.CategoryId]), equal, part.Key,
                [.. WorksOf(part).Select(work => new PartChange(
                    ofWork[work.Key], work.Key, work.Min(use => use.At), work.Sum(use => use.Quantity), [.. work]))]));
        }).Where(row => row.Changes.Count > 0).ToList();

        Dictionary<OperationColumnId, OperationFigure> FiguresOf(EqualUse row)
        {
            var site = question.Sites[row.Group.SiteId];
            var known = row.Assets.FindAll(asset => running[asset.Id].Known.Count > 0);
            var minutes = known.Sum(asset => running[asset.Id].Minutes);
            var during = row.Changes.Where(change => running[change.AssetId].Covers(change.At)).Sum(change => change.Quantity);
            var intervals = IntervalsOf(row.Changes);
            var suppliers = vendors[(row.Group.SiteId, row.PartId)].ToList();
            var noVendor = SeesPurchases(purchases, site.Id) && site.ShowsVendors
                ? OperationGap.NoPurchase
                : OperationGap.NoRight;
            var hasVendor = site.ShowsVendors && suppliers.Count > 0;
            return new Dictionary<OperationColumnId, OperationFigure>
            {
                [OperationColumnId.Site] = OperationFigure.Of(site.Name),
                [OperationColumnId.AssetGroup] = OperationFigure.Of(row.Name),
                [OperationColumnId.AssetCount] = OperationFigure.Number(row.Assets.Count),
                [OperationColumnId.Part] = OperationFigure.Of(parts[row.PartId].Name),
                [OperationColumnId.Unit] = OperationFigure.Of(parts[row.PartId].Unit),
                [OperationColumnId.Vendor] = hasVendor
                    ? OperationFigure.Of(string.Join(", ", suppliers.Select(vendor => vendor.Name).Order(question.Names)))
                    : OperationFigure.Missing(noVendor),
                [OperationColumnId.SupplierLink] = hasVendor
                    ? OperationFigure.Of(OperationTerm.LinkUncertain)
                    : OperationFigure.Missing(noVendor),
                [OperationColumnId.Uses] = OperationFigure.Count(row.Changes.Select(change => change.WorkId)),
                [OperationColumnId.Used] = OperationFigure.Number(row.Changes.Sum(change => change.Quantity)),
                [OperationColumnId.AssetsWithHours] = OperationFigure.Number(known.Count),
                [OperationColumnId.RunningMinutes] = OperationFigure.Number(
                    known.Count == 0 ? null : minutes, OperationGap.HoursUnknown),
                [OperationColumnId.UsePerHour] = known.Count == 0
                    ? OperationFigure.Missing(OperationGap.HoursUnknown)
                    : minutes == 0
                        ? OperationFigure.Missing(OperationGap.NoHours)
                        : OperationFigure.Number(decimal.Round(
                            during * MinutesInHour / minutes, RateDigits, MidpointRounding.AwayFromZero)),
                [OperationColumnId.CostPerUse] = site.ShowsCosts
                    ? CostOf(row.Changes)
                    : OperationFigure.Missing(OperationGap.NoRight),
                [OperationColumnId.Intervals] = OperationFigure.Number(intervals.Count),
                [OperationColumnId.ChangeDays] = OperationFigure.Number(
                    OperationTime.Median(intervals) is { } days ? decimal.Round(days, 1) : null, OperationGap.NoSamples),
            };
        }

        return new OperationSheet(
            [
                .. rows.OrderBy(row => question.Sites[row.Group.SiteId].Name, question.Names).ThenBy(row => row.Group.SiteId)
                    .ThenBy(row => row.Name, question.Names).ThenBy(row => row.Assets[0].Id)
                    .ThenBy(row => parts[row.PartId].Name, question.Names).ThenBy(row => row.PartId)
                    .Select(row => new OperationLine($"{row.Assets.Min(asset => asset.Id)}|{row.PartId}", FiguresOf(row))),
            ],
            new OperationLine(string.Empty, new Dictionary<OperationColumnId, OperationFigure>
            {
                [OperationColumnId.Uses] = OperationFigure.Count(
                    rows.SelectMany(row => row.Changes).Select(change => change.WorkId)),
                [OperationColumnId.Used] = OperationFigure.Missing(OperationGap.NotComparable),
                [OperationColumnId.UsePerHour] = OperationFigure.Missing(OperationGap.NotComparable),
                [OperationColumnId.CostPerUse] = OperationFigure.Missing(OperationGap.NotComparable),
                [OperationColumnId.ChangeDays] = OperationFigure.Missing(OperationGap.NotComparable),
            }));
    }

    /// <summary>Whoever only looks at the stock learns nothing about the orders, as in the list of the orders.</summary>
    private static bool SeesPurchases(PurchaseView view, Guid siteId) => view.Has(Permission.ManagePurchases, siteId)
        || view.Has(Permission.ApprovePurchases, siteId) || view.Has(Permission.ReceiveStock, siteId);

    private static DateOnly MonthOf(OperationQuestion question, Guid siteId, DateTimeOffset at)
    {
        var day = question.Sites[siteId].Zone.DayOf(at);
        return new DateOnly(day.Year, day.Month, 1);
    }

    /// <summary>Assets of one kind, brand and model are equal. One without a model is equal to no other.</summary>
    private static EqualGroup EqualTo(Asset asset) => string.IsNullOrWhiteSpace(asset.Model)
        ? new EqualGroup(asset.FacilityId, asset.CategoryId, null, null, asset.Id)
        : new EqualGroup(asset.FacilityId, asset.CategoryId, asset.Brand, asset.Model, null);

    private static string NameOf(Asset asset, string category) => string.IsNullOrWhiteSpace(asset.Model)
        ? $"{asset.Code} {asset.Name}"
        : string.Join(' ', new[] { category, asset.Brand, asset.Model }.Where(word => !string.IsNullOrWhiteSpace(word)));

    /// <summary>The works that kept something of the part. What went back to the shelf was not used.</summary>
    private static IEnumerable<IGrouping<Guid, PartUse>> WorksOf(IEnumerable<PartUse> rows) =>
        rows.Where(row => row.WorkId is not null).GroupBy(row => row.WorkId!.Value)
            .Where(work => work.Sum(row => row.Quantity) > 0);

    /// <summary>The days between two uses of the part on the same asset.</summary>
    private static List<decimal> IntervalsOf(List<PartChange> changes) =>
    [
        .. changes.GroupBy(change => change.AssetId).SelectMany(asset =>
        {
            var times = asset.Select(change => change.At).Order().ToList();
            return times.Zip(times.Skip(1), (earlier, later) => (decimal)(later - earlier).TotalDays);
        }),
    ];

    /// <summary>What the parts of one use cost. A use whose parts have no cost is left out and never counts as free.</summary>
    private static OperationFigure CostOf(List<PartChange> changes)
    {
        var amounts = changes.Where(change => change.Uses.TrueForAll(use => use is { UnitCost: not null, Currency: not null }))
            .SelectMany(change => change.Uses.GroupBy(use => use.Currency!).Select(part => new OperationAmount(
                part.Key, part.Sum(use => use.Quantity * use.UnitCost!.Value))))
            .GroupBy(amount => amount.Currency, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new OperationAmount(group.Key, PurchaseMoney.Round(group.Average(amount => amount.Amount))))
            .ToList();
        return amounts.Count == 0
            ? OperationFigure.Missing(OperationGap.NoCost)
            : new OperationFigure(new OperationCell(Amounts: amounts));
    }

    /// <param name="isPart">Whether rows of a site were left out because their money is hidden.</param>
    private static OperationFigure MoneyOf(
        List<PartDelivery> rows, bool isShown, Func<IEnumerable<PartDelivery>, decimal?> sum, bool isPart = false)
    {
        if (!isShown)
        {
            return OperationFigure.Missing(OperationGap.NoRight);
        }

        var amounts = rows.GroupBy(row => row.Currency, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => (group.Key, Sum: sum(group))).Where(row => row.Sum is not null)
            .Select(row => new OperationAmount(row.Key, row.Sum!.Value)).ToList();
        OperationGap? hidden = isPart ? OperationGap.NoRight : null;
        return amounts.Count == 0
            ? OperationFigure.Missing(hidden ?? OperationGap.NoPurchase)
            : new OperationFigure(new OperationCell(Amounts: amounts, Gap: hidden));
    }

    private static decimal? AmountOf(IEnumerable<PartDelivery> rows) => rows.Sum(row => row.Net);

    /// <returns>Null when everything of these days went back, so that nothing has a price.</returns>
    private static decimal? PriceOf(IEnumerable<PartDelivery> rows)
    {
        var kept = rows.ToList();
        var quantity = kept.Sum(row => row.Quantity);
        return quantity > 0 ? PurchaseMoney.UnitPrice(kept.Sum(row => row.Net), quantity) : null;
    }

    /// <summary>What arrived in the period and what went back, at the price of the order without tax.</summary>
    private async Task<List<PartDelivery>> ReadDeliveriesAsync(
        OperationQuestion question, PurchaseView view, CancellationToken cancellationToken)
    {
        var (sites, start, end) = (question.SiteIds, question.Start, question.End);
        var rows = (await (
            from line in context.PurchaseReceiptLines
            join receipt in context.PurchaseReceipts on line.ReceiptId equals receipt.Id
            join order in context.OrdersFor(view) on line.OrderId equals order.Id
            join version in context.PurchaseOrderVersions
                on new { line.OrderId, Number = line.VersionNumber } equals new { version.OrderId, version.Number }
            join ordered in context.PurchaseOrderLines on line.OrderLineId equals ordered.Id
            where sites.Contains(line.FacilityId) && receipt.RecordedAt >= start && receipt.RecordedAt < end
            orderby line.Id
            select new
            {
                line.FacilityId,
                line.PartId,
                order.VendorId,
                line.Quantity,
                OrderedQuantity = ordered.Quantity,
                ordered.Net,
                version.Currency,
                receipt.RecordedAt,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken)).Whole();
        return rows.FindAll(row => question.Sites[row.FacilityId].Covers(row.RecordedAt)).ConvertAll(row => new PartDelivery(
            row.FacilityId, row.PartId, row.VendorId, row.Quantity,
            PurchaseMoney.Share(row.Net, row.Quantity, row.OrderedQuantity), row.Currency, row.RecordedAt));
    }

    /// <summary>Everybody who ever delivered one of the parts to the site, as far as the reader sees the orders.</summary>
    private async Task<ILookup<(Guid SiteId, Guid PartId), VendorName>> ReadVendorsAsync(
        OperationQuestion question, PurchaseView view, Guid[] partIds, CancellationToken cancellationToken)
    {
        var (sites, end) = (question.SiteIds, question.End);
        return (await (
            from line in context.PurchaseReceiptLines
            join receipt in context.PurchaseReceipts on line.ReceiptId equals receipt.Id
            join order in context.OrdersFor(view) on line.OrderId equals order.Id
            join vendor in context.Vendors on order.VendorId equals vendor.Id
            where sites.Contains(line.FacilityId) && partIds.Contains(line.PartId) && line.SourceLineId == null
                && receipt.RecordedAt < end
            select new { line.FacilityId, line.PartId, vendor.Id, vendor.Name }).Distinct().ToListAsync(cancellationToken))
            .ToLookup(row => (row.FacilityId, row.PartId), row => new VendorName(row.Id, row.Name));
    }

    /// <summary>What was handed out in the period, less what came back. A return stands on the day when it came back.</summary>
    private async Task<List<PartUse>> ReadUsesAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var sites = question.SiteIds;
        return (await stock.Movements(
                StockView.Of(question.Grants, question.UserId), new MovementFilter(From: question.Start, Until: question.End))
            .Where(row => sites.Contains(row.FacilityId)
                && (row.Kind == StockMovementKind.Issue || row.Kind == StockMovementKind.Return))
            .OrderBy(row => row.Id)
            .Select(row => new PartUse(
                row.FacilityId, row.PartId, row.WorkOrderId, -row.Quantity, row.UnitCost, row.Currency, row.MovedAt))
            .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken)).Whole()
            .FindAll(row => question.Sites[row.SiteId].Covers(row.At));
    }

    private async Task<Dictionary<Guid, PartName>> ReadPartsAsync(Guid[] ids, CancellationToken cancellationToken) =>
        await context.Parts.Where(row => ids.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new PartName($"{row.Sku} {row.Name}", row.Unit), cancellationToken);

    /// <summary>The faults among the works that used a part, as far as the reader sees them.</summary>
    private async Task<HashSet<Guid>> ReadFaultsAsync(
        OperationQuestion question, List<PartUse> uses, CancellationToken cancellationToken)
    {
        var ids = uses.Select(row => row.WorkId).OfType<Guid>().Distinct().ToArray();
        var found = await works.VisibleOrNone(question.Grants, question.UserId).AsNoTracking()
            .Where(row => ids.Contains(row.Id)).ToListAsync(cancellationToken);
        return [.. (await kinds.ReadAsync(found, cancellationToken)).Where(row => row.Value.IsFault).Select(row => row.Key)];
    }

    private async Task<Dictionary<Guid, Guid>> ReadAssetsOfWorksAsync(
        OperationQuestion question, List<PartUse> uses, CancellationToken cancellationToken)
    {
        var ids = uses.Select(row => row.WorkId).OfType<Guid>().Distinct().ToArray();
        return await works.VisibleOrNone(question.Grants, question.UserId)
            .Where(row => ids.Contains(row.Id) && row.AssetId != null)
            .ToDictionaryAsync(row => row.Id, row => row.AssetId!.Value, cancellationToken);
    }

    private sealed record VendorName(Guid Id, string Name);

    private sealed record PartName(string Name, PartUnit Unit);

    private sealed record PartDelivery(
        Guid SiteId, Guid PartId, Guid VendorId, decimal Quantity, decimal Net, string Currency, DateTimeOffset At);

    private sealed record PartUse(
        Guid SiteId, Guid PartId, Guid? WorkId, decimal Quantity, decimal? UnitCost, string? Currency, DateTimeOffset At);

    /// <summary>One work that put the part into an asset.</summary>
    private sealed record PartChange(Guid AssetId, Guid WorkId, DateTimeOffset At, decimal Quantity, List<PartUse> Uses);

    private sealed record EqualGroup(Guid SiteId, Guid CategoryId, string? Brand, string? Model, Guid? Alone);

    private sealed record EqualUse(EqualGroup Group, string Name, List<Asset> Assets, Guid PartId, List<PartChange> Changes);
}
