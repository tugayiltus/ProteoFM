using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Purchasing;

/// <param name="Price">Names the code under which the vendor sells the part.</param>
public sealed record NewQuoteLine([property: JsonRequired] Guid PartId, [property: JsonRequired] PurchasePrice Price);

/// <param name="ValidFrom">A day at the organization. The first and the last day count.</param>
public sealed record NewSupplierOffer(
    [property: JsonRequired] Guid VendorId, string? Reference, [property: JsonRequired] string Currency,
    [property: JsonRequired] DateOnly ValidFrom, [property: JsonRequired] DateOnly ValidUntil,
    [property: JsonRequired] IReadOnlyList<NewQuoteLine> Lines);

public sealed record QuoteLineItem(Guid Id, Guid PartId, string Sku, string PartName, PartUnit Unit, PurchasePrice Price);

/// <param name="CatalogNumber">The number of the imported catalogue. Null for an offer that somebody typed in.</param>
/// <param name="Obstacle">Why nothing can be chosen from it today. Null when it is valid.</param>
public sealed record SupplierOfferItem(
    Guid Id, NamedReference Vendor, int? CatalogNumber, string? Reference, string Currency, DateOnly ValidFrom,
    DateOnly ValidUntil, OfferObstacle? Obstacle, DateTimeOffset? WithdrawnAt, IReadOnlyList<QuoteLineItem> Lines,
    int Version);

public sealed record SupplierOfferFilter(Guid? VendorId = null, Guid? PartId = null, bool? IsWithdrawn = null);

/// <summary>Keeps what vendors ask for parts, and compares it (ADR-0067).</summary>
public sealed class SupplierOfferService(
    ProteoDbContext context, PurchaseGate gate, EventRecorder events, TimeProvider clock)
{
    public const int MostLines = 200;

    public Task<Page<SupplierOfferItem>> ListAsync(
        ActiveSession active, SupplierOfferFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return gate.ReadAsync(active, async (view, token) =>
        {
            var vendors = Vendors(view);
            var rows = context.SupplierOffers.AsNoTracking().Where(row => vendors.Any(vendor => vendor.Id == row.VendorId)
                && (filter.VendorId == null || row.VendorId == filter.VendorId)
                && (filter.IsWithdrawn == null || (row.WithdrawnAt != null) == filter.IsWithdrawn)
                && (filter.PartId == null
                    || context.QuoteLines.Any(line => line.OfferId == row.Id && line.PartId == filter.PartId)));
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<SupplierOfferItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>What the vendors of a site ask for a quantity of a part, the lowest price of a unit first.</summary>
    public Task<PurchaseComparison> CompareAsync(
        ActiveSession active, Guid facilityId, Guid partId, decimal quantity, CancellationToken cancellationToken) =>
        gate.ReadAsync(active, async (view, token) =>
        {
            if (!view.Has(Permission.ManagePurchases, facilityId) && !view.Has(Permission.ApprovePurchases, facilityId))
            {
                throw PurchaseRefusals.Forbidden();
            }

            var unit = await context.Parts.Where(row => row.Id == partId).Select(row => (PartUnit?)row.Unit)
                .SingleOrDefaultAsync(token) ?? throw FieldChecks.NotSupported("partId");
            StockRules.RequireQuantity("quantity", quantity, unit);
            return await context.CompareAsync(
                facilityId, partId, quantity, await context.TodayAsync(clock, token), token);
        }, cancellationToken);

    public Task<SupplierOfferItem> CreateAsync(
        ActiveSession active, NewSupplierOffer offer, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(offer);
        Check(offer);
        return gate.WriteAsync<SupplierOfferItem>(active, key, async (view, token) =>
        {
            RequirePurchaser(view);
            if (!await Vendors(view).AnyAsync(row => row.Id == offer.VendorId && row.IsActive, token))
            {
                throw FieldChecks.NotSupported("vendorId");
            }

            await CheckLinesAsync(offer.Lines, token);
            var row = new SupplierOffer
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                VendorId = offer.VendorId,
                Reference = string.IsNullOrWhiteSpace(offer.Reference) ? null : offer.Reference.Trim(),
                Currency = offer.Currency,
                ValidFrom = offer.ValidFrom,
                ValidUntil = offer.ValidUntil,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            context.AddRange(offer.Lines.Select(line => LineOf(row, line)));
            events.Audit("supplier_offer.added", SupplierOffer.Subject, row.Id, active.UserId);
            return new(
                $"{collection}/{row.Id}", async token => (await DescribeAsync([row], token))[0],
                "purchase.vendor_code_repeated");
        }, cancellationToken);
    }

    /// <summary>Takes an offer back. Orders that copied a price from it keep the price.</summary>
    public Task<SupplierOfferItem> WithdrawAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return gate.WriteAsync<SupplierOfferItem>(active, key, async (view, token) =>
        {
            var row = await context.SupplierOffers.FromSql($"SELECT * FROM org.supplier_offers WHERE id = {id} FOR UPDATE")
                .SingleOrDefaultAsync(token);
            if (row is null || !await Vendors(view).AnyAsync(vendor => vendor.Id == row.VendorId, token))
            {
                throw PurchaseRefusals.NotFound();
            }

            RequirePurchaser(view);
            PurchaseRefusals.RequireVersion(row.Version, version);
            if (row.WithdrawnAt is not null)
            {
                throw PurchaseRefusals.WrongStatus();
            }

            row.WithdrawnAt = clock.GetUtcNow();
            row.Version++;
            events.Audit("supplier_offer.withdrawn", SupplierOffer.Subject, id, active.UserId);
            return new(location, async token => (await DescribeAsync([row], token))[0]);
        }, cancellationToken);
    }

    internal static QuoteLine LineOf(SupplierOffer offer, NewQuoteLine line) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = offer.TenantId,
        VendorId = offer.VendorId,
        OfferId = offer.Id,
        PartId = line.PartId,
        VendorCode = line.Price.VendorCode!.Trim(),
        PackSize = line.Price.PackSize,
        PackPrice = line.Price.PackPrice,
        DiscountPercent = line.Price.DiscountPercent,
        TaxPercent = line.Price.TaxPercent,
        Carriage = line.Price.Carriage,
        DeliveryDays = line.Price.DeliveryDays,
    };

    /// <summary>Offers name prices, so only whoever buys or approves sees them.</summary>
    private IQueryable<Vendor> Vendors(PurchaseView view)
    {
        var buys = AccessRules.ScopeOf(view.Grants, Permission.ManagePurchases);
        var approves = AccessRules.ScopeOf(view.Grants, Permission.ApprovePurchases);
        return buys is null && approves is null
            ? throw PurchaseRefusals.Forbidden()
            : context.VendorsIn(buys is { IsWholeOrganization: true } || approves is { IsWholeOrganization: true }
                ? new AccessScope(null)
                : new AccessScope([.. buys?.FacilityIds ?? [], .. approves?.FacilityIds ?? []]));
    }

    private static void RequirePurchaser(PurchaseView view)
    {
        if (!view.HasAny(Permission.ManagePurchases))
        {
            throw PurchaseRefusals.Forbidden();
        }
    }

    private static void Check(NewSupplierOffer offer)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("reference", offer.Reference, Lengths.Name);
        errors.CheckCurrency("currency", offer.Currency);
        if (offer.ValidUntil < offer.ValidFrom)
        {
            errors["validUntil"] = ["not_supported"];
        }

        if (offer.Lines is not { Count: > 0 })
        {
            errors["lines"] = ["required"];
        }
        else if (offer.Lines.Count > MostLines)
        {
            errors["lines"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        for (var index = 0; index < offer.Lines!.Count; index++)
        {
            errors.CheckText($"lines[{index}].vendorCode", offer.Lines[index].Price.VendorCode, Lengths.Name);
        }

        RejectedException.ThrowIfAny(errors);
    }

    private async Task CheckLinesAsync(IReadOnlyList<NewQuoteLine> lines, CancellationToken cancellationToken)
    {
        var ids = lines.Select(line => line.PartId).Distinct().ToArray();
        var units = await context.Parts.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Unit, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        for (var index = 0; index < lines.Count; index++)
        {
            if (units.TryGetValue(lines[index].PartId, out var unit))
            {
                errors.CheckPrice($"lines[{index}].", lines[index].Price, unit);
            }
            else
            {
                errors[$"lines[{index}].partId"] = ["not_supported"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    private async Task<List<SupplierOfferItem>> DescribeAsync(
        List<SupplierOffer> rows, CancellationToken cancellationToken)
    {
        var today = await context.TodayAsync(clock, cancellationToken);
        var ids = rows.Select(row => row.Id).ToArray();
        var vendorIds = rows.Select(row => row.VendorId).Distinct().ToArray();
        var vendors = await context.Vendors.Where(row => vendorIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var catalogIds = rows.Select(row => row.CatalogVersionId).OfType<Guid>().Distinct().ToArray();
        var catalogs = await context.CatalogVersions.Where(row => catalogIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Number, cancellationToken);
        var lines = (await context.QuoteLines.AsNoTracking().Where(line => ids.Contains(line.OfferId))
            .Join(context.Parts, line => line.PartId, part => part.Id, (line, part) => new { line, part.Sku, part.Name, part.Unit })
            .OrderBy(row => row.Sku).ThenBy(row => row.line.VendorCode).ToListAsync(cancellationToken))
            .ToLookup(row => row.line.OfferId, row => new QuoteLineItem(
                row.line.Id, row.line.PartId, row.Sku, row.Name, row.Unit, SupplierPrices.PriceOf(row.line)));
        return
        [
            .. rows.Select(row => new SupplierOfferItem(
                row.Id, new NamedReference(row.VendorId, vendors[row.VendorId]),
                row.CatalogVersionId is { } catalog ? catalogs[catalog] : null, row.Reference, row.Currency, row.ValidFrom,
                row.ValidUntil, SupplierPrices.ObstacleOf(row, today), row.WithdrawnAt, [.. lines[row.Id]], row.Version)),
        ];
    }
}
