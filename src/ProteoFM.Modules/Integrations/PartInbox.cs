using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// Turns the catalogue and the stock report of an outside system into quick parts. A line that does not fit goes to a review
/// and leaves the others alone.
/// </summary>
public sealed class PartInbox(ProteoDbContext context, EventRecorder events, TimeProvider clock)
{
    private const int MostItems = 1000;

    /// <summary>Clocks of two systems are never quite the same.</summary>
    private static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(5);

    internal static async Task<Guid> FindWarehouseAsync(
        ProteoDbContext context, Guid facilityId, string code, string field, CancellationToken cancellationToken) =>
        await context.Warehouses.Where(row => row.FacilityId == facilityId && row.Code == code && row.IsActive)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken)
        ?? throw FieldChecks.NotSupported(field);

    internal static async Task<Guid> FindSupplierAsync(
        ProteoDbContext context, Guid facilityId, string code, string field, CancellationToken cancellationToken) =>
        await context.VendorsIn(new AccessScope([facilityId]))
            .Where(row => row.ExternalCode != null && row.ExternalCode == code && row.IsActive)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken)
        ?? throw FieldChecks.NotSupported(field);

    internal async Task ApplyCatalogAsync(
        InboxEvent entry, Connector connector, OutsideCatalog content, CancellationToken cancellationToken)
    {
        Check(content);
        var warehouseId = await FindWarehouseAsync(
            context, entry.FacilityId, content.WarehouseCode, "catalog.warehouseCode", cancellationToken);
        var vendorId = await FindSupplierAsync(
            context, entry.FacilityId, content.SupplierCode, "catalog.supplierCode", cancellationToken);
        await RequireSitesOfSupplierAsync(connector, vendorId, cancellationToken);
        var lines = await SortAsync(entry, vendorId, content.Items, cancellationToken);
        var earlier = await ReplaceAsync(entry.SourceSystem, warehouseId, vendorId, cancellationToken);
        if (lines.Count == 0)
        {
            return;
        }

        var catalog = await AddCatalogAsync(entry.TenantId, vendorId, connector.CreatedBy, cancellationToken);
        foreach (var chunk in lines.Chunk(SupplierOfferService.MostLines))
        {
            var offer = new SupplierOffer
            {
                Id = Guid.CreateVersion7(),
                TenantId = entry.TenantId,
                VendorId = vendorId,
                CatalogVersionId = catalog.Id,
                Currency = content.Currency,
                ValidFrom = content.ValidFrom,
                ValidUntil = content.ValidUntil,
                CreatedBy = connector.CreatedBy,
                CreatedAt = catalog.CreatedAt,
            };
            context.Add(offer);
            foreach (var (item, partId) in chunk)
            {
                var quote = SupplierOfferService.LineOf(
                    offer, new NewQuoteLine(partId, item.Price with { VendorCode = item.Code.Trim() }));
                var before = earlier.GetValueOrDefault(item.Code.Trim());
                context.Add(quote);
                context.Add(new QuickPart
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = entry.TenantId,
                    SourceSystem = entry.SourceSystem,
                    FacilityId = entry.FacilityId,
                    WarehouseId = warehouseId,
                    VendorId = vendorId,
                    PartId = partId,
                    OutsideCode = item.Code.Trim(),
                    MakerCode = Clean(item.MakerCode),
                    Variant = Clean(item.Variant),
                    QuoteLineId = quote.Id,
                    StockQuantity = before?.StockQuantity,
                    StockAt = before?.StockAt,
                    UpdatedAt = catalog.CreatedAt,
                });
            }
        }
    }

    internal async Task ApplyStockAsync(InboxEvent entry, OutsideStock content, CancellationToken cancellationToken)
    {
        Check(content);
        var warehouseId = await FindWarehouseAsync(
            context, entry.FacilityId, content.WarehouseCode, "stock.warehouseCode", cancellationToken);
        var parts = await context.QuickParts
            .Where(row => row.SourceSystem == entry.SourceSystem && row.WarehouseId == warehouseId)
            .ToListAsync(cancellationToken);
        var byCode = parts.ToLookup(row => row.OutsideCode, StringComparer.Ordinal);
        var codes = content.Items.Select(item => item.Code.Trim()).ToList();
        var reviews = await FindReviewsAsync(entry.SourceSystem, null, codes, cancellationToken);
        var ofSuppliers = await context.SkuReviews
            .Where(row => row.SourceSystem == entry.SourceSystem && row.VendorId != null && codes.Contains(row.OutsideCode)
                && (row.State == SkuReviewState.Open || row.State == SkuReviewState.Dismissed))
            .Select(row => row.OutsideCode).ToListAsync(cancellationToken);
        foreach (var item in content.Items)
        {
            var code = item.Code.Trim();
            var review = reviews.GetValueOrDefault(code);
            if (review is { State: SkuReviewState.Dismissed })
            {
                continue;
            }

            // The part that a person named also counts while the code waits in the review again.
            var named = review?.PartId is { } partId ? parts.FindAll(row => row.PartId == partId) : [.. byCode[code]];
            if (named.Count == 0 || named.DistinctBy(row => row.PartId).Skip(1).Any())
            {
                // An unknown code that a catalogue brought to the review waits there with a better reason, or a person dismissed
                // it. A code that was settled and fits no longer comes back to the person.
                var reason = named.Count == 0 ? SkuReviewReason.UnknownCode : SkuReviewReason.AmbiguousCode;
                if (review is not { State: SkuReviewState.Open }
                    && (reason == SkuReviewReason.AmbiguousCode || !ofSuppliers.Contains(code)))
                {
                    Review(reviews, entry, null, code, null, null, reason);
                }

                continue;
            }

            foreach (var part in named.Where(row => row.StockAt is null || row.StockAt < content.At))
            {
                (part.StockQuantity, part.StockAt) = (item.Quantity, content.At.ToUniversalTime());
            }

            if (review is { State: SkuReviewState.Open })
            {
                review.State = review.PartId is null ? SkuReviewState.Resolved : SkuReviewState.Mapped;
                review.Version++;
            }
        }
    }

    /// <summary>
    /// The prices of a supplier count at each of its sites. So only a connection that has them all sends its catalogue. The
    /// refusal names no site, because the connection may not know of it.
    /// </summary>
    private async Task RequireSitesOfSupplierAsync(
        Connector connector, Guid vendorId, CancellationToken cancellationToken)
    {
        if (!await context.ManagesVendorAsync(new AccessScope(connector.FacilityIds), vendorId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "integration.supplier_sites");
        }
    }

    private static void Check(OutsideCatalog content)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckCurrency("catalog.currency", content.Currency);
        if (content.ValidUntil < content.ValidFrom)
        {
            errors["catalog.validUntil"] = ["not_supported"];
        }

        CheckCodes(errors, "catalog.items", content.Items?.Select(item => item?.Code).ToList());
        for (var index = 0; index < content.Items?.Count; index++)
        {
            var (item, field) = (content.Items[index], $"catalog.items[{index}]");
            errors.CheckOptionalText($"{field}.sku", item?.Sku, Lengths.Code);
            errors.CheckOptionalText($"{field}.name", item?.Name, Lengths.Name);
            errors.CheckOptionalText($"{field}.makerCode", item?.MakerCode, Lengths.Name);
            errors.CheckOptionalText($"{field}.variant", item?.Variant, Lengths.Name);
            if (item?.Price is null)
            {
                errors[$"{field}.price"] = ["required"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    private void Check(OutsideStock content)
    {
        var errors = new Dictionary<string, string[]>();
        if (content.At > clock.GetUtcNow() + ClockDifference)
        {
            errors["stock.at"] = ["not_supported"];
        }

        CheckCodes(errors, "stock.items", content.Items?.Select(item => item?.Code).ToList());
        for (var index = 0; index < content.Items?.Count; index++)
        {
            // The finest unit. The figure is information, so a part of a piece does no harm.
            errors.CheckQuantity(
                $"stock.items[{index}].quantity", content.Items[index]?.Quantity, PartUnit.Kilogram, mayBeZero: true);
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void CheckCodes(Dictionary<string, string[]> errors, string field, List<string?>? codes)
    {
        if (codes is not { Count: > 0 and <= MostItems })
        {
            errors[field] = [codes is { Count: > 0 } ? "not_supported" : "required"];
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < codes.Count; index++)
        {
            errors.CheckText($"{field}[{index}].code", codes[index], Lengths.Name);
            if (codes[index] is { } code && !seen.Add(code.Trim()))
            {
                errors[$"{field}[{index}].code"] = ["not_supported"];
            }
        }
    }

    /// <summary>
    /// Keeps the lines whose part and price are certain. The others go to the review. A code that a person dismissed counts for
    /// nothing until a person names its part.
    /// </summary>
    private async Task<List<(OutsideCatalogItem Item, Guid PartId)>> SortAsync(
        InboxEvent entry, Guid vendorId, IReadOnlyList<OutsideCatalogItem> all, CancellationToken cancellationToken)
    {
        var reviews = await FindReviewsAsync(
            entry.SourceSystem, vendorId, all.Select(item => item.Code.Trim()), cancellationToken);
        var items = all.Where(
            item => reviews.GetValueOrDefault(item.Code.Trim()) is not { State: SkuReviewState.Dismissed }).ToList();
        var numbers = items.Select(item => item.Sku?.Trim()).OfType<string>().Distinct().ToList();
        var named = reviews.Values.Select(row => row.PartId).OfType<Guid>().ToList();
        var parts = await context.Parts.AsNoTracking()
            .Where(row => row.IsActive && (numbers.Contains(row.Sku) || named.Contains(row.Id)))
            .ToListAsync(cancellationToken);
        var found = items.Select(item => (Item: item, Part: reviews.GetValueOrDefault(item.Code.Trim()) is { PartId: { } partId }
            ? parts.Find(row => row.Id == partId)
            : parts.Find(row => row.Sku == item.Sku?.Trim()))).ToList();
        var uses = found.Where(line => line.Part is not null).CountBy(line => line.Part!.Id).ToDictionary();
        var good = new List<(OutsideCatalogItem, Guid)>();
        foreach (var (item, part) in found)
        {
            var code = item.Code.Trim();
            var reason = IsOtherSku(item, part, reviews.GetValueOrDefault(code), parts)
                ? SkuReviewReason.OtherSku
                : ReasonOf(item, part, uses);
            if (reason is { } wrong)
            {
                Review(reviews, entry, vendorId, code, Clean(item.Sku), Clean(item.Name), wrong);
                continue;
            }

            good.Add((item, part!.Id));
            if (reviews.GetValueOrDefault(code) is { State: SkuReviewState.Open } settled)
            {
                settled.State = settled.PartId is null ? SkuReviewState.Resolved : SkuReviewState.Mapped;
                settled.Version++;
            }
        }

        return good;
    }

    /// <summary>
    /// The outside system names another part of ours than the person did. That is fine once a person named the part with this
    /// very number in view.
    /// </summary>
    private static bool IsOtherSku(OutsideCatalogItem item, Part? part, SkuReview? review, List<Part> parts) =>
        part is not null && review?.PartId is not null && Clean(item.Sku) is { } sku && sku != part.Sku
        && sku != review.ConfirmedSku && parts.Exists(row => row.Sku == sku);

    private static SkuReviewReason? ReasonOf(OutsideCatalogItem item, Part? part, Dictionary<Guid, int> uses)
    {
        if (part is null)
        {
            return SkuReviewReason.UnknownSku;
        }

        if (uses[part.Id] > 1)
        {
            return SkuReviewReason.DuplicateSku;
        }

        var errors = new Dictionary<string, string[]>();
        errors.CheckPrice("", item.Price, part.Unit);
        return errors.Count > 0 ? SkuReviewReason.WrongPrice : null;
    }

    private async Task<Dictionary<string, SkuReview>> FindReviewsAsync(
        string sourceSystem, Guid? vendorId, IEnumerable<string> codes, CancellationToken cancellationToken)
    {
        var wanted = codes.ToList();
        return await context.SkuReviews
            .Where(row => row.SourceSystem == sourceSystem && row.VendorId == vendorId && wanted.Contains(row.OutsideCode))
            .ToDictionaryAsync(row => row.OutsideCode, StringComparer.Ordinal, cancellationToken);
    }

    private void Review(
        Dictionary<string, SkuReview> reviews, InboxEvent entry, Guid? vendorId, string code, string? sku,
        string? name, SkuReviewReason reason)
    {
        var now = clock.GetUtcNow();
        if (reviews.GetValueOrDefault(code) is not { } review)
        {
            context.Add(new SkuReview
            {
                Id = Guid.CreateVersion7(),
                TenantId = entry.TenantId,
                SourceSystem = entry.SourceSystem,
                VendorId = vendorId,
                OutsideCode = code,
                Sku = sku,
                Name = name,
                Reason = reason,
                SeenAt = now,
            });
            return;
        }

        (review.Sku, review.Name, review.Reason, review.SeenAt) = (sku, name, reason, now);
        review.State = SkuReviewState.Open;
        review.Version++;
    }

    /// <summary>Takes the earlier catalogue of the store away, with its prices. The stock figures live on by their code.</summary>
    private async Task<Dictionary<string, QuickPart>> ReplaceAsync(
        string sourceSystem, Guid warehouseId, Guid vendorId, CancellationToken cancellationToken)
    {
        var rows = context.QuickParts.Where(
            row => row.SourceSystem == sourceSystem && row.WarehouseId == warehouseId && row.VendorId == vendorId);
        var earlier = await rows.AsNoTracking().ToListAsync(cancellationToken);
        var quotes = earlier.Select(row => row.QuoteLineId).ToList();
        var offers = await context.QuoteLines.Where(row => quotes.Contains(row.Id)).Select(row => row.OfferId).Distinct()
            .ToListAsync(cancellationToken);
        foreach (var offer in await context.SupplierOffers
            .FromSql($"SELECT * FROM org.supplier_offers WHERE id = ANY ({offers}) AND withdrawn_at IS NULL ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken))
        {
            offer.WithdrawnAt = clock.GetUtcNow();
            offer.Version++;
        }

        await rows.ExecuteDeleteAsync(cancellationToken);
        return earlier.ToDictionary(row => row.OutsideCode, StringComparer.Ordinal);
    }

    private async Task<CatalogVersion> AddCatalogAsync(
        Guid tenantId, Guid vendorId, Guid madeBy, CancellationToken cancellationToken)
    {
        var last = await context.CatalogVersions.Where(row => row.VendorId == vendorId)
            .MaxAsync(row => (int?)row.Number, cancellationToken) ?? 0;
        var catalog = new CatalogVersion
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            VendorId = vendorId,
            Number = last + 1,
            CreatedBy = madeBy,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(catalog);
        events.Audit("supplier_catalog.imported", CatalogVersion.Subject, catalog.Id, null, new { number = catalog.Number });
        return catalog;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
