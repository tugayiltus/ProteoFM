using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Parts;

/// <summary>The facilities whose stock a person sees, and those whose costs they see. Costs are null when there are none.</summary>
public sealed record StockView(AccessScope Stock, AccessScope? Costs)
{
    /// <summary>The catalogue belongs to no facility, so the right at one of them shows its costs.</summary>
    public bool SeesCatalogueCosts => Costs is not null;

    public bool SeesCostsAt(Guid facilityId) => Costs?.Includes(facilityId) == true;

    /// <summary>The rights of the person, for the work behind the stock. Without them nobody sees any work.</summary>
    internal IReadOnlyCollection<AccessGrant> Grants { get; init; } = [];

    internal Guid UserId { get; init; }

    /// <summary>What a person sees. Somebody without the right to look at stock sees none.</summary>
    internal static StockView Of(IReadOnlyCollection<AccessGrant> grants, Guid userId) => new(
        AccessRules.ScopeOf(grants, Permission.ViewStock) ?? new AccessScope([]),
        AccessRules.ScopeOf(grants, Permission.ViewStockCosts))
    {
        Grants = grants,
        UserId = userId,
    };
}

/// <summary>Reads parts and stock. Quantities never leave the facilities that the person sees.</summary>
public sealed class StockReader(ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders)
{
    internal static readonly StockView Everything = new(new AccessScope(null), new AccessScope(null));

    public Task<T> ReadAsync<T>(
        ActiveSession active, Func<StockView, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(read);
        return access.ExecuteForMemberAsync(
            active,
            (grants, token) => AccessRules.ScopeOf(grants, Permission.ViewStock) is null
                ? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden")
                : read(StockView.Of(grants, active.UserId), token),
            cancellationToken);
    }

    /// <summary>The work that the person sees. Only of this work the stock tells the number.</summary>
    internal IQueryable<WorkOrder> KnownWork(StockView view) =>
        AccessRules.ScopeOf(view.Grants, Permission.ViewWorkOrders) is null
            ? context.WorkOrders.Where(_ => false)
            : workOrders.Visible(view.Grants, view.UserId);

    /// <summary>
    /// The work whose use of stock the person can hear of. Whoever hands parts out sees what is held in the store without
    /// seeing the work, but nothing at all tells of sensitive work that is not theirs, nor of work of a type outside their
    /// limit (ADR-0054).
    /// </summary>
    internal IQueryable<WorkOrder> UnhiddenWork(StockView view) => context.WorkOrders.Within(context, view.UserId);

    internal IQueryable<StockBalance> Balances(AccessScope scope)
    {
        var facilities = scope.FacilityIds;
        return context.StockBalances
            .Where(row => facilities == null || facilities.Contains(row.FacilityId));
    }

    internal IQueryable<Warehouse> Warehouses(AccessScope scope)
    {
        var facilities = scope.FacilityIds;
        return context.Warehouses
            .Where(row => facilities == null || facilities.Contains(row.FacilityId));
    }

    internal IQueryable<PartItem> Describe(IQueryable<Part> parts, StockView view)
    {
        var stock = Balances(view.Stock);
        var showsCosts = view.SeesCatalogueCosts;
        return parts.Select(row => new PartItem(
            row.Id, row.Sku, row.Name, row.Category, row.Barcode, row.Unit, StockRules.AllowsFractions(row.Unit),
            row.Properties, row.SupplierCode, row.SupplierName, row.LeadTimeDays, row.MinimumStock, row.MaximumStock,
            row.ReorderPoint, showsCosts ? row.UnitCost : null, showsCosts ? row.Currency : null, row.IsActive,
            stock.Where(balance => balance.PartId == row.Id).Sum(balance => balance.OnHand),
            stock.Where(balance => balance.PartId == row.Id).Sum(balance => balance.Reserved),
            context.Files.Where(file => file.PartId == row.Id && file.ScanState == FileScanState.Clean)
                .OrderBy(file => file.CreatedAt).Select(file => (Guid?)file.Id).FirstOrDefault(),
            row.Version));
    }

    internal static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");
}
