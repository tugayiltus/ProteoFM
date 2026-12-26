using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>The facilities whose stock a person sees, and those whose costs they see. Costs are null when there are none.</summary>
public sealed record StockView(AccessScope Stock, AccessScope? Costs)
{
    /// <summary>The catalogue belongs to no facility, so the right at one of them shows its costs.</summary>
    public bool SeesCatalogueCosts => Costs is not null;

    public bool SeesCostsAt(Guid facilityId) => Costs?.Includes(facilityId) == true;
}

/// <summary>Reads parts and stock. Quantities never leave the facilities that the person sees.</summary>
public sealed class StockReader(ProteoDbContext context, OrganizationAccess access)
{
    internal static readonly StockView Everything = new(new AccessScope(null), new AccessScope(null));

    public Task<T> ReadAsync<T>(
        ActiveSession active, Func<StockView, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        return access.ExecuteForMemberAsync(active, (grants, token) =>
        {
            var stock = AccessRules.ScopeOf(grants, Permission.ViewStock)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            return read(new StockView(stock, AccessRules.ScopeOf(grants, Permission.ViewStockCosts)), token);
        }, cancellationToken);
    }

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
