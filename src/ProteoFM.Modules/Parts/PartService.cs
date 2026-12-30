using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>
/// Keeps the catalogue of parts. Whoever sees stock somewhere reads it. It belongs to the organization, so only somebody who
/// manages parts in the whole organization writes it.
/// </summary>
public sealed class PartService(
    ProteoDbContext context, OrganizationAccess access, StockReader stock, AssetReader assets, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    internal const int MostProperties = 50;
    private const int LongestLeadTime = 3650;
    private const string CodeTaken = "part.code_taken";
    private const string LinkExists = "part.link_exists";

    public Task<Page<PartItem>> ListAsync(
        ActiveSession active, PartFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var rows = Narrow(view, filter);
            var found = await stock.Describe(rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Sku)
                .Skip(page.Offset).Take(page.Size), view).ToListAsync(token);
            return new Page<PartItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PartDetails> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, (grants, token) =>
        {
            var seen = AccessRules.ScopeOf(grants, Permission.ViewStock)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            return DescribeAsync(
                id, new StockView(seen, AccessRules.ScopeOf(grants, Permission.ViewStockCosts)),
                AccessRules.ScopeOf(grants, Permission.ViewAssetNames), token);
        }, cancellationToken);

    /// <summary>
    /// Finds the part of a scanned or typed code: its barcode, otherwise its SKU. This only reads. No scan ever moves stock.
    /// </summary>
    public Task<PartItem> LookupAsync(ActiveSession active, string? code, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", code, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
        var scanned = code!.Trim();
        var sku = Normalize(scanned);
        return stock.ReadAsync(active, async (view, token) =>
            await stock.Describe(
                context.Parts.AsNoTracking().Where(row => row.Barcode == scanned || row.NormalizedSku == sku)
                    .OrderBy(row => row.Barcode == scanned ? 0 : 1).Take(1), view)
                .SingleOrDefaultAsync(token) ?? throw StockReader.NotFound(), cancellationToken);
    }

    /// <summary>
    /// How many parts there are per category, supplier, warehouse or bin. A part stands under each store that has some of it.
    /// </summary>
    public Task<Page<PartGroup>> GroupAsync(
        ActiveSession active, PartGrouping by, PartFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var parts = Narrow(view, filter);
            var stored = stock.Balances(view.Stock)
                .Where(row => row.OnHand > 0 && parts.Any(part => part.Id == row.PartId));
            var language = active.Language;
            var groups = by switch
            {
                PartGrouping.Category => parts.GroupBy(row => row.Category)
                    .Select(group => new GroupRow { Name = group.Key, Parts = group.Count() })
                    .OrderByText(row => row.Name, language),
                PartGrouping.Supplier => parts.GroupBy(row => row.SupplierName)
                    .Select(group => new GroupRow { Name = group.Key, Parts = group.Count() })
                    .OrderByText(row => row.Name, language),
                PartGrouping.Warehouse => context.Warehouses
                    .Select(place => new GroupRow
                    {
                        Id = place.Id,
                        Name = place.Name,
                        Parts = stored.Where(row => row.WarehouseId == place.Id).Select(row => row.PartId).Distinct().Count(),
                    }).Where(group => group.Parts > 0).OrderByText(row => row.Name, language).ThenBy(row => row.Id),
                PartGrouping.Bin => context.Bins
                    .Select(place => new GroupRow
                    {
                        Id = place.Id,
                        Name = place.Code,
                        Parts = stored.Where(row => row.BinId == place.Id).Select(row => row.PartId).Distinct().Count(),
                    }).Where(group => group.Parts > 0).OrderByText(row => row.Name, language).ThenBy(row => row.Id),
                _ => throw FieldChecks.NotSupported("by"),
            };
            var found = await groups.Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<PartGroup>(
                [.. found.Select(row => new PartGroup(row.Id, row.Name, row.Parts))], await groups.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PartDetails> CreateAsync(
        ActiveSession active, PartContent part, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(part);
        Check(part);
        return WriteAsync(active, key, collection, CodeTaken, token =>
        {
            var row = new Part
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Sku = part.Sku.Trim(),
                NormalizedSku = Normalize(part.Sku),
                Name = part.Name.Trim(),
                Unit = part.Unit,
                CreatedAt = clock.GetUtcNow(),
            };
            Apply(row, part);
            context.Add(row);
            events.Audit("part.created", Part.Subject, row.Id, active.UserId);
            return Task.FromResult(row.Id);
        }, cancellationToken);
    }

    /// <summary>
    /// Changes a part. Its unit stays once the ledger counts in it. The worker compares every store with the new levels.
    /// </summary>
    public Task<PartDetails> UpdateAsync(
        ActiveSession active, Guid id, PartChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change);
        return WriteAsync(active, key, collection, CodeTaken, async token =>
        {
            var row = await LockAsync(id, token);
            if (row.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (row.Unit != change.Unit && await HasQuantitiesAsync(id, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "part.unit_in_use");
            }

            row.Sku = change.Sku.Trim();
            row.NormalizedSku = Normalize(change.Sku);
            row.Name = change.Name.Trim();
            row.Unit = change.Unit;
            row.IsActive = change.IsActive;
            Apply(row, change);
            row.Version++;
            events.Audit("part.changed", Part.Subject, id, active.UserId);
            var now = clock.GetUtcNow();
            foreach (var balance in await context.StockBalances.FromSql(
                $"SELECT * FROM org.stock_balances WHERE part_id = {id} ORDER BY bin_id FOR UPDATE").ToListAsync(token))
            {
                balance.CheckDueAt ??= now;
            }

            return id;
        }, cancellationToken);
    }

    /// <summary>
    /// Says that another part can stand in for this one. It holds in this direction only, and nothing is exchanged by itself.
    /// </summary>
    public Task<PartDetails> AddEquivalentAsync(
        ActiveSession active, Guid id, NewEquivalent equivalent, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(equivalent);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", equivalent.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return equivalent.EquivalentId == id
            ? throw FieldChecks.NotSupported("equivalentId")
            : WriteAsync(active, key, collection, LinkExists, async token =>
            {
                // Two people can link the same two parts in opposite directions. Nobody waits in a circle, because both
                // parts are held in the same order.
                var parts = await context.Parts.FromSql(
                    $"SELECT * FROM org.parts WHERE id IN ({id}, {equivalent.EquivalentId}) ORDER BY id FOR UPDATE")
                    .ToListAsync(token);
                if (!parts.Exists(row => row.Id == id))
                {
                    throw StockReader.NotFound();
                }

                if (parts.Count == 1)
                {
                    throw FieldChecks.NotSupported("equivalentId");
                }

                context.Add(new PartEquivalent
                {
                    TenantId = active.TenantId,
                    PartId = id,
                    EquivalentId = equivalent.EquivalentId,
                    Reason = equivalent.Reason.Trim(),
                    CreatedBy = active.UserId,
                    CreatedAt = clock.GetUtcNow(),
                });
                events.Audit(
                    "part.equivalent_added", Part.Subject, id, active.UserId, new { equivalentId = equivalent.EquivalentId });
                return id;
            }, cancellationToken);
    }

    public Task<PartDetails> RemoveEquivalentAsync(
        ActiveSession active, Guid id, Guid equivalentId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key: null, string.Empty, LinkExists, async token =>
        {
            context.Remove(await context.PartEquivalents.SingleOrDefaultAsync(
                row => row.PartId == id && row.EquivalentId == equivalentId, token) ?? throw StockReader.NotFound());
            events.Audit("part.equivalent_removed", Part.Subject, id, active.UserId, new { equivalentId });
            return id;
        }, cancellationToken);
    }

    /// <summary>Says that an asset uses this part.</summary>
    public Task<PartDetails> AddAssetAsync(
        ActiveSession active, Guid id, NewPartAsset link, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(link);
        return WriteAsync(active, key, collection, LinkExists, async token =>
        {
            await LockAsync(id, token);
            if (!await context.Assets.AnyAsync(row => row.Id == link.AssetId, token))
            {
                throw FieldChecks.NotSupported("assetId");
            }

            context.Add(new PartAsset
            {
                TenantId = active.TenantId,
                PartId = id,
                AssetId = link.AssetId,
                CreatedAt = clock.GetUtcNow(),
            });
            events.Audit("part.asset_added", Part.Subject, id, active.UserId, new { assetId = link.AssetId });
            return id;
        }, cancellationToken);
    }

    public Task<PartDetails> RemoveAssetAsync(
        ActiveSession active, Guid id, Guid assetId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key: null, string.Empty, LinkExists, async token =>
        {
            context.Remove(await context.PartAssets.SingleOrDefaultAsync(
                row => row.PartId == id && row.AssetId == assetId, token) ?? throw StockReader.NotFound());
            events.Audit("part.asset_removed", Part.Subject, id, active.UserId, new { assetId });
            return id;
        }, cancellationToken);
    }

    internal static string Normalize(string sku) => sku.Trim().ToUpperInvariant();

    private Task<PartDetails> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, string duplicateCode,
        Func<CancellationToken, Task<Guid>> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageParts, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var id = await change(token);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync(duplicateCode, token);

            // An own role can hold this right without the ones to see stock or prices.
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            return await DescribeAsync(
                id, StockView.Of(grants, active.UserId), AccessRules.ScopeOf(grants, Permission.ViewAssetNames), token);
        }, cancellationToken);

    private async Task<Part> LockAsync(Guid id, CancellationToken cancellationToken) =>
        await context.Parts.FromSql($"SELECT * FROM org.parts WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken) ?? throw StockReader.NotFound();

    private async Task<bool> HasQuantitiesAsync(Guid id, CancellationToken cancellationToken) =>
        await context.StockBalances.AnyAsync(row => row.PartId == id, cancellationToken)
        || await context.PartNeeds.AnyAsync(row => row.PartId == id, cancellationToken)
        || await context.TemplateParts.AnyAsync(row => row.PartId == id, cancellationToken);

    private IQueryable<Part> Narrow(StockView view, PartFilter filter)
    {
        var category = Clean(filter.Category);
        var supplier = Clean(filter.Supplier);
        if (!FieldChecks.CanBeStored(category) || !FieldChecks.CanBeStored(supplier))
        {
            throw FieldChecks.NotSupported("filter");
        }

        var balances = stock.Balances(view.Stock);
        var rows = context.Parts.Where(row =>
            (filter.IsActive == null || row.IsActive == filter.IsActive)
            && (category == null || row.Category == category)
            && (supplier == null || row.SupplierName == supplier)
            && (filter.AssetId == null
                || context.PartAssets.Any(link => link.PartId == row.Id && link.AssetId == filter.AssetId)));
        if (filter.WarehouseId is { } warehouseId)
        {
            rows = rows.Where(row => balances.Any(
                balance => balance.PartId == row.Id && balance.WarehouseId == warehouseId && balance.OnHand > 0));
        }

        if (filter.BinId is { } binId)
        {
            rows = rows.Where(row => balances.Any(
                balance => balance.PartId == row.Id && balance.BinId == binId && balance.OnHand > 0));
        }

        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            return rows;
        }

        var pattern = SearchPattern.Containing(filter.Search);
        return rows.Where(row =>
            EF.Functions.ILike(row.Sku.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Barcode!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Category!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.SupplierCode!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.SupplierName!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || balances.Any(balance => balance.PartId == row.Id && balance.OnHand > 0
                && (context.Bins.Any(bin => bin.Id == balance.BinId
                        && EF.Functions.ILike(bin.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape))
                    || context.Warehouses.Any(place => place.Id == balance.WarehouseId
                        && EF.Functions.ILike(place.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)))));
    }

    /// <param name="id">The part.</param>
    /// <param name="view">The facilities whose stock and costs the person sees.</param>
    /// <param name="names">The facilities whose assets the person knows by name, or null for none.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    private async Task<PartDetails> DescribeAsync(
        Guid id, StockView view, AccessScope? names, CancellationToken cancellationToken)
    {
        var part = await stock.Describe(context.Parts.AsNoTracking().Where(row => row.Id == id), view)
            .SingleOrDefaultAsync(cancellationToken) ?? throw StockReader.NotFound();
        var balances = stock.Balances(view.Stock);
        var equivalents = await context.PartEquivalents.Where(row => row.PartId == id)
            .Join(context.Parts, row => row.EquivalentId, other => other.Id, (row, other) => new { row, other })
            .OrderBy(pair => pair.other.Sku)
            .Select(pair => new EquivalentPart(
                pair.other.Id, pair.other.Sku, pair.other.Name, pair.row.Reason,
                balances.Where(balance => balance.PartId == pair.other.Id)
                    .Sum(balance => balance.OnHand - balance.Reserved)))
            .ToListAsync(cancellationToken);
        var linked = names is null
            ? []
            : await assets.Within(names)
                .Where(row => context.PartAssets.Any(link => link.PartId == id && link.AssetId == row.Id))
                .OrderBy(row => row.Code).Select(row => new PartAssetItem(row.Id, row.Code, row.Name))
                .ToListAsync(cancellationToken);
        return new PartDetails(part, equivalents, linked);
    }

    private static void Apply(Part row, PartContent content)
    {
        row.Category = Clean(content.Category);
        row.Barcode = Clean(content.Barcode);
        row.Properties =
            [.. content.Properties.Select(property => new PartProperty(property.Name.Trim(), property.Value.Trim()))];
        row.SupplierCode = Clean(content.SupplierCode);
        row.SupplierName = Clean(content.SupplierName);
        row.LeadTimeDays = content.LeadTimeDays;
        row.MinimumStock = content.MinimumStock;
        row.MaximumStock = content.MaximumStock;
        row.ReorderPoint = content.ReorderPoint;
        row.UnitCost = content.UnitCost;
        row.Currency = content.Currency;
    }

    private static void Check(PartContent part)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("sku", part.Sku, Lengths.Code);
        errors.CheckText("name", part.Name, Lengths.Name);
        errors.CheckOptionalText("category", part.Category, Lengths.Name);
        errors.CheckOptionalText("barcode", part.Barcode, Lengths.Name);
        errors.CheckOptionalText("supplierCode", part.SupplierCode, Lengths.Name);
        errors.CheckOptionalText("supplierName", part.SupplierName, Lengths.Name);
        if (!Enum.IsDefined(part.Unit))
        {
            errors["unit"] = ["not_supported"];
        }

        if (part.LeadTimeDays is < 0 or > LongestLeadTime)
        {
            errors["leadTimeDays"] = ["not_supported"];
        }

        errors.CheckQuantity("minimumStock", part.MinimumStock, part.Unit, mayBeZero: true);
        errors.CheckQuantity("maximumStock", part.MaximumStock, part.Unit);
        errors.CheckQuantity("reorderPoint", part.ReorderPoint, part.Unit, mayBeZero: true);
        CheckLevels(errors, part);
        CheckCost(errors, part);
        CheckProperties(errors, part.Properties);
        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>Without a largest stock nobody knows how much to order, so a reorder point needs one.</summary>
    private static void CheckLevels(Dictionary<string, string[]> errors, PartContent part)
    {
        if (part.ReorderPoint is not null && part.MaximumStock is null)
        {
            errors.TryAdd("maximumStock", ["required"]);
        }

        if (part.MinimumStock > part.MaximumStock)
        {
            errors.TryAdd("minimumStock", ["not_supported"]);
        }

        if (part.ReorderPoint > part.MaximumStock)
        {
            errors.TryAdd("reorderPoint", ["not_supported"]);
        }
    }

    private static void CheckCost(Dictionary<string, string[]> errors, PartContent part)
    {
        if (part.UnitCost is { } cost
            && (cost < 0 || cost > StockRules.LargestQuantity || cost != decimal.Round(cost, StockRules.CostPlaces)))
        {
            errors["unitCost"] = ["not_supported"];
        }

        if (part.UnitCost is null != part.Currency is null)
        {
            errors[part.Currency is null ? "currency" : "unitCost"] = ["required"];
        }
        else if (part.Currency is { } currency
            && (currency.Length != StockRules.CurrencyLength || !currency.All(char.IsAsciiLetterUpper)))
        {
            errors["currency"] = ["not_supported"];
        }
    }

    private static void CheckProperties(Dictionary<string, string[]> errors, IReadOnlyList<PartProperty> properties)
    {
        if (properties.Count > MostProperties)
        {
            errors["properties"] = ["too_long"];
            return;
        }

        for (var index = 0; index < properties.Count; index++)
        {
            errors.CheckText($"properties.{index}.name", properties[index].Name, Lengths.Code);
            errors.CheckText($"properties.{index}.value", properties[index].Value, Lengths.Name);
        }

        if (properties.GroupBy(row => row.Name?.Trim(), StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
        {
            errors.TryAdd("properties", ["not_supported"]);
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private sealed class GroupRow
    {
        public Guid? Id { get; init; }

        public string? Name { get; init; }

        public int Parts { get; init; }
    }
}
