using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Costs;

/// <param name="Period">Days in the time zone of each site. Null: all.</param>
public sealed record CostFilter(
    Guid? FacilityId = null, Guid? AssetId = null, Guid? WorkOrderId = null, Guid? DepartmentId = null,
    CostKind? Kind = null, WorkPeriod? Period = null, string? Currency = null);

/// <param name="CostOn">The day in the time zone of the site.</param>
/// <param name="Amount">Below zero for a return and for a line that takes another back.</param>
/// <param name="UnitPrice">The price of one hour or of one unit of the part.</param>
/// <param name="VendorId">Only with the right to see vendors at the site.</param>
/// <param name="ReversesId">The line that this one takes back.</param>
public sealed record CostItem(
    Guid Id, Guid FacilityId, Guid? AssetId, string? AssetName, Guid? WorkOrderId, string? WorkOrderNumber,
    Guid? DepartmentId, string? DepartmentName, CostKind Kind, DateOnly CostOn, decimal Amount, string Currency,
    int? Minutes, decimal? Quantity, decimal? UnitPrice, Guid? PartId, string? PartName, Guid? VendorId, string? VendorName,
    Guid? VendorJobId, string? Description, Guid? ReversesId, bool IsReversed, DateTimeOffset CreatedAt);

/// <param name="IsWithoutLabour">Labour was left out, because the person may not read its rate.</param>
public sealed record CostPage(IReadOnlyList<CostItem> Items, int Total, bool IsWithoutLabour);

/// <summary>The cost in one currency. Amounts in different currencies are never added up.</summary>
/// <param name="Labour">Null when all labour was left out.</param>
/// <param name="Total">The sum of the kinds that are here.</param>
public sealed record CostTotal(
    string Currency, decimal? Labour, decimal Parts, decimal OutsideService, decimal Other, decimal Total);

/// <summary>
/// The cost that the person may see. Work that is hidden from them is missing in every line and in every sum, and nothing says
/// that something is missing. So two people can get different sums for the same question. Labour is only for whoever may manage
/// costs at its site and read the rate behind it. For everybody else the sums are without it and say so.
/// </summary>
/// <param name="UncountedMinutes">Ended time on visible work that no rate fits yet.</param>
/// <param name="UnpricedMovements">Issues of parts for visible work that had no price when they were handed out.</param>
/// <param name="IsWithoutLabour">At least one line of labour was left out.</param>
public sealed record CostSummary(
    IReadOnlyList<CostTotal> Totals, int UncountedMinutes, int UnpricedMovements, bool IsWithoutLabour);

/// <summary>The lines that a person may see, always together with the labour that was left out for them.</summary>
internal sealed record CostLines(IQueryable<CostEntry> Shown, IQueryable<CostEntry> LeftOut);

/// <summary>
/// The one door to the lines of cost. A line needs the right to see costs at its site, and a line of work needs that the
/// person sees the work. Labour also needs the right to manage costs at its site and to read its rate: the minutes of everybody stand in the list of
/// time, so any amount of labour would tell what a colleague earns. Lists, sums, budgets and files all start here (ADR-0068).
/// </summary>
public sealed class CostReader(ProteoDbContext context, WorkOrderReader workOrders, TimeProvider clock)
{
    internal CostLines Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ViewStockCosts)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        var everywhere = scope.IsWholeOrganization;
        var sites = (scope.FacilityIds ?? []).ToArray();
        var seen = workOrders.VisibleOrNone(grants, userId);
        var all = context.CostEntries.Where(row => (everywhere || sites.Contains(row.FacilityId))
            && (row.WorkOrderId == null || seen.Any(work => work.Id == row.WorkOrderId)));
        var managed = AccessRules.ScopeOf(grants, Permission.ManageCosts);
        var seesAll = managed?.IsWholeOrganization == true;
        var managedSites = (managed?.FacilityIds ?? []).ToArray();
        var rates = context.CostRates.ReadableIn(managed);
        var shown = all.Where(row => row.Kind != CostKind.Labour
            || ((seesAll || managedSites.Contains(row.FacilityId)) && rates.Any(rate => rate.Id == row.RateId)));
        return new CostLines(shown, all.Where(row => !shown.Any(line => line.Id == row.Id)));
    }

    internal CostLines Find(IReadOnlyCollection<AccessGrant> grants, Guid userId, CostFilter filter)
    {
        var lines = Visible(grants, userId);
        return new CostLines(Match(lines.Shown, filter), Match(lines.LeftOut, filter));
    }

    private static IQueryable<CostEntry> Match(IQueryable<CostEntry> rows, CostFilter filter)
    {
        var from = filter.Period?.From;
        var to = filter.Period?.To;
        return rows.Where(row =>
            (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
            && (filter.AssetId == null || row.AssetId == filter.AssetId)
            && (filter.WorkOrderId == null || row.WorkOrderId == filter.WorkOrderId)
            && (filter.DepartmentId == null || row.DepartmentId == filter.DepartmentId)
            && (filter.Kind == null || row.Kind == filter.Kind)
            && (filter.Currency == null || row.Currency == filter.Currency)
            && (from == null || row.CostOn >= from) && (to == null || row.CostOn <= to));
    }

    internal async Task<List<CostItem>> ReadAsync(
        IQueryable<CostEntry> rows, IReadOnlyCollection<AccessGrant> grants, int offset, int size,
        CancellationToken cancellationToken)
    {
        var vendors = AccessRules.ScopeOf(grants, Permission.ViewVendors);
        var found = await rows.OrderByDescending(row => row.CostOn).ThenByDescending(row => row.CreatedAt)
            .ThenByDescending(row => row.Id).Skip(offset).Take(size)
            .Select(row => new
            {
                Line = row,
                Asset = context.Assets.Where(asset => asset.Id == row.AssetId).Select(asset => asset.Name).FirstOrDefault(),
                Work = context.WorkOrders.Where(work => work.Id == row.WorkOrderId)
                    .Select(work => new { work.Year, work.Sequence }).FirstOrDefault(),
                Department = context.Departments.Where(department => department.Id == row.DepartmentId)
                    .Select(department => department.Name).FirstOrDefault(),
                Part = context.Parts.Where(part => part.Id == row.PartId).Select(part => part.Name).FirstOrDefault(),
                Vendor = context.Vendors.Where(vendor => vendor.Id == row.VendorId).Select(vendor => vendor.Name)
                    .FirstOrDefault(),
                IsReversed = context.CostEntries.Any(other => other.ReversesId == row.Id),
            }).AsNoTracking().ToListAsync(cancellationToken);
        return found.ConvertAll(row =>
        {
            var seesVendor = vendors?.Includes(row.Line.FacilityId) == true;
            return new CostItem(
                row.Line.Id, row.Line.FacilityId, row.Line.AssetId, row.Asset, row.Line.WorkOrderId,
                row.Work is { } work ? string.Create(CultureInfo.InvariantCulture, $"{work.Year}-{work.Sequence:D5}") : null,
                row.Line.DepartmentId, row.Department, row.Line.Kind, row.Line.CostOn,
                row.Line.Amount, row.Line.Currency, row.Line.Minutes,
                row.Line.Quantity, row.Line.UnitPrice, row.Line.PartId, row.Part,
                seesVendor ? row.Line.VendorId : null, seesVendor ? row.Vendor : null, seesVendor ? row.Line.VendorJobId : null,
                row.Line.Description, row.Line.ReversesId, row.IsReversed, row.Line.CreatedAt);
        });
    }

    internal static async Task<List<CostTotal>> SumAsync(
        IQueryable<CostEntry> rows, bool isWithoutLabour, CancellationToken cancellationToken)
    {
        var sums = await rows.GroupBy(row => new { row.Currency, row.Kind })
            .Select(group => new { group.Key.Currency, group.Key.Kind, Sum = group.Sum(row => row.Amount) })
            .ToListAsync(cancellationToken);
        return
        [
            .. sums.GroupBy(row => row.Currency).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group =>
            {
                var kinds = group.ToDictionary(row => row.Kind, row => row.Sum);
                return new CostTotal(
                    group.Key, kinds.TryGetValue(CostKind.Labour, out var labour) ? labour : isWithoutLabour ? null : 0, kinds.GetValueOrDefault(CostKind.Part),
                    kinds.GetValueOrDefault(CostKind.OutsideService), kinds.GetValueOrDefault(CostKind.Other),
                    kinds.Values.Sum());
            }),
        ];
    }

    internal async Task<CostSummary> SummarizeAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, CostFilter filter, CancellationToken cancellationToken)
    {
        var lines = Find(grants, userId, filter);
        var isWithoutLabour = await lines.LeftOut.AnyAsync(cancellationToken);
        var totals = await SumAsync(lines.Shown, isWithoutLabour, cancellationToken);
        var minutes = 0;
        var movements = 0;
        var scope = AccessRules.ScopeOf(grants, Permission.ViewStockCosts);
        var sites = scope?.FacilityIds;
        var zones = await context.Facilities.Where(row => (sites == null || sites.Contains(row.Id))
                && (filter.FacilityId == null || row.Id == filter.FacilityId))
            .Select(row => new { row.Id, row.TimeZone }).ToListAsync(cancellationToken);
        foreach (var zone in zones.GroupBy(row => row.TimeZone, row => row.Id))
        {
            var (start, end) = (filter.Period ?? WorkPeriod.Always).In(zone.Key, clock.GetUtcNow());
            var places = zone.ToArray();
            var works = workOrders.VisibleOrNone(grants, userId).Where(work => places.Contains(work.FacilityId)
                && work.SampleSetId == null
                && (filter.AssetId == null || work.AssetId == filter.AssetId)
                && (filter.WorkOrderId == null || work.Id == filter.WorkOrderId)
                && (filter.DepartmentId == null || filter.DepartmentId == (context.Assets
                    .Where(asset => asset.Id == work.AssetId).Select(asset => asset.DepartmentId).FirstOrDefault()
                        ?? work.DepartmentId)));
            if (filter.Kind is null or CostKind.Labour)
            {
                minutes += await context.TimeEntries.Where(row => row.Minutes > 0 && row.StartedAt >= start
                        && row.StartedAt < end && works.Any(work => work.Id == row.WorkOrderId)
                        && !context.CostEntries.Any(line => line.TimeEntryId == row.Id))
                    .SumAsync(row => row.Minutes ?? 0, cancellationToken);
            }

            if (filter.Kind is null or CostKind.Part)
            {
                movements += await context.StockMovements.CountAsync(
                    row => row.Kind == StockMovementKind.Issue && row.UnitCost == null && row.MovedAt >= start
                        && row.MovedAt < end && works.Any(work => work.Id == row.WorkOrderId), cancellationToken);
            }
        }

        return new CostSummary(totals, minutes, movements, isWithoutLabour);
    }
}
