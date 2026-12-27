using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

public sealed record NewWarehouse(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] string Code, [property: JsonRequired] string Name);

public sealed record WarehouseChange(
    [property: JsonRequired] string Code, [property: JsonRequired] string Name, [property: JsonRequired] bool IsActive,
    [property: JsonRequired] int Version);

public sealed record WarehouseItem(
    Guid Id, Guid FacilityId, string FacilityName, string Code, string Name, bool IsActive, int Version);

public sealed record NewBin([property: JsonRequired] string Code);

public sealed record BinChange(
    [property: JsonRequired] string Code, [property: JsonRequired] bool IsActive, [property: JsonRequired] int Version);

public sealed record BinItem(Guid Id, Guid WarehouseId, string Code, bool IsActive, int Version);

/// <summary>Keeps the stores of the facilities and their bins. A place that still has parts cannot be closed.</summary>
public sealed class WarehouseService(
    ProteoDbContext context, OrganizationAccess access, StockReader stock, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private const string CodeTaken = "warehouse.code_taken";

    public Task<Page<WarehouseItem>> ListAsync(
        ActiveSession active, Guid? facilityId, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var rows = stock.Warehouses(view.Stock).Where(row =>
                (facilityId == null || row.FacilityId == facilityId) && (isActive == null || row.IsActive == isActive));
            var found = await Describe(rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size)).ToListAsync(token);
            return new Page<WarehouseItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WarehouseItem> CreateAsync(
        ActiveSession active, NewWarehouse warehouse, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(warehouse);
        Check(warehouse.Code, warehouse.Name);
        return WriteAsync(active, key, async (scope, token) =>
        {
            if (!scope.Includes(warehouse.FacilityId)
                || !await context.Facilities.AnyAsync(row => row.Id == warehouse.FacilityId, token))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            var row = new Warehouse
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = warehouse.FacilityId,
                Code = warehouse.Code.Trim(),
                Name = warehouse.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("warehouse.created", Warehouse.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return await FindItemAsync(row.Id, token);
        }, cancellationToken);
    }

    public Task<WarehouseItem> UpdateAsync(
        ActiveSession active, Guid id, WarehouseChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change.Code, change.Name);
        return WriteAsync(active, key, async (scope, token) =>
        {
            // The movements hold the warehouse as well, so nothing comes in while it closes.
            var row = await LockAsync(scope, id, token);
            RequireVersion(row.Version, change.Version);
            if (row.IsActive && !change.IsActive
                && await context.StockBalances.AnyAsync(balance => balance.WarehouseId == id && balance.OnHand > 0, token))
            {
                throw NotEmpty();
            }

            if (!row.IsActive && change.IsActive)
            {
                await CheckStockAsync(id, token);
            }

            row.Code = change.Code.Trim();
            row.Name = change.Name.Trim();
            row.IsActive = change.IsActive;
            row.Version++;
            events.Audit("warehouse.changed", Warehouse.Subject, id, active.UserId);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return await FindItemAsync(id, token);
        }, cancellationToken);
    }

    public Task<Page<BinItem>> ListBinsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            if (!await stock.Warehouses(view.Stock).AnyAsync(row => row.Id == id, token))
            {
                throw StockReader.NotFound();
            }

            var rows = context.Bins.Where(row => row.WarehouseId == id);
            var found = await rows.OrderByText(row => row.Code, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new BinItem(row.Id, row.WarehouseId, row.Code, row.IsActive, row.Version))
                .ToListAsync(token);
            return new Page<BinItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<BinItem> CreateBinAsync(
        ActiveSession active, Guid id, NewBin bin, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(bin);
        Check(bin.Code);
        return WriteAsync(active, key, async (scope, token) =>
        {
            var warehouse = await LockAsync(scope, id, token);
            var row = new Bin
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = warehouse.FacilityId,
                WarehouseId = id,
                Code = bin.Code.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("bin.created", Bin.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return ToItem(row);
        }, cancellationToken);
    }

    public Task<BinItem> UpdateBinAsync(
        ActiveSession active, Guid id, Guid binId, BinChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change.Code);
        return WriteAsync(active, key, async (scope, token) =>
        {
            await LockAsync(scope, id, token);
            var row = await context.Bins.SingleOrDefaultAsync(bin => bin.Id == binId && bin.WarehouseId == id, token)
                ?? throw StockReader.NotFound();
            RequireVersion(row.Version, change.Version);
            if (row.IsActive && !change.IsActive
                && await context.StockBalances.AnyAsync(balance => balance.BinId == binId && balance.OnHand > 0, token))
            {
                throw NotEmpty();
            }

            row.Code = change.Code.Trim();
            row.IsActive = change.IsActive;
            row.Version++;
            events.Audit("bin.changed", Bin.Subject, binId, active.UserId);
            idempotency.Complete(key, $"{collection}/{binId}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return ToItem(row);
        }, cancellationToken);
    }

    private Task<T> WriteAsync<T>(
        ActiveSession active, WriteKey? key, Func<AccessScope, CancellationToken, Task<T>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageParts, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            return await change(scope, token);
        }, cancellationToken);

    /// <summary>
    /// Nothing is proposed for a store that is out of use, so its parts are compared when it comes back. The caller holds the
    /// store.
    /// </summary>
    private async Task CheckStockAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var balance in await context.StockBalances.FromSql(
            $"SELECT * FROM org.stock_balances WHERE warehouse_id = {id} ORDER BY part_id, bin_id FOR UPDATE")
            .ToListAsync(cancellationToken))
        {
            balance.CheckDueAt ??= now;
        }
    }

    private async Task<Warehouse> LockAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var row = await context.Warehouses.FromSql($"SELECT * FROM org.warehouses WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        return row is not null && scope.Includes(row.FacilityId) ? row : throw StockReader.NotFound();
    }

    private async Task<WarehouseItem> FindItemAsync(Guid id, CancellationToken cancellationToken) =>
        await Describe(context.Warehouses.Where(row => row.Id == id)).SingleAsync(cancellationToken);

    private IQueryable<WarehouseItem> Describe(IQueryable<Warehouse> rows) => rows.Select(row => new WarehouseItem(
        row.Id, row.FacilityId, context.Facilities.First(facility => facility.Id == row.FacilityId).Name, row.Code,
        row.Name, row.IsActive, row.Version));

    private static BinItem ToItem(Bin row) => new(row.Id, row.WarehouseId, row.Code, row.IsActive, row.Version);

    private static void RequireVersion(int present, int seen)
    {
        if (present != seen)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }

    private static void Check(string code, string? name = null)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", code, Lengths.Code);
        if (name is not null)
        {
            errors.CheckText("name", name, Lengths.Name);
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static RejectedException NotEmpty() => new(RejectionKind.Conflict, "warehouse.not_empty");
}
