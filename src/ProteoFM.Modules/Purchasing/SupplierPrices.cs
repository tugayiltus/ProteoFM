using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Purchasing;

/// <summary>Why an offer is shown but cannot be chosen.</summary>
public enum OfferObstacle
{
    Expired,
    NotYetValid,
}

/// <summary>What an offer costs for the quantity that somebody wants.</summary>
/// <param name="Rank">1 for the lowest price of a unit. Null when it cannot be chosen or the offers cannot be ranked.</param>
/// <param name="OrderedQuantity">The quantity in whole packs, which can be more than somebody wants.</param>
/// <param name="UnitPrice">The price of one unit with discount and carriage and without tax.</param>
public sealed record ComparedOffer(
    int? Rank, OfferObstacle? Obstacle, Guid QuoteLineId, Guid OfferId, string? Reference, NamedReference Vendor,
    string VendorCode, string Currency, decimal PackSize, decimal PackPrice, decimal DiscountPercent, decimal TaxPercent,
    decimal Carriage, int? DeliveryDays, DateOnly ValidFrom, DateOnly ValidUntil, decimal Packs, decimal OrderedQuantity,
    decimal UnitPrice, decimal Net, decimal Tax, decimal Gross);

/// <param name="IsRanked">
/// False when the offers that can be chosen name different currencies. There is no exchange rate, so none of them is cheaper.
/// </param>
public sealed record PurchaseComparison(
    Guid PartId, Guid FacilityId, decimal Quantity, bool IsRanked, IReadOnlyList<ComparedOffer> Offers);

/// <summary>Compares what the vendors of a site ask for a part.</summary>
internal static class SupplierPrices
{
    public static async Task<PurchaseComparison> CompareAsync(
        this ProteoDbContext context, Guid facilityId, Guid partId, decimal quantity, DateOnly today,
        CancellationToken cancellationToken)
    {
        var vendors = context.VendorsIn(new AccessScope([facilityId])).Where(row => row.IsActive);
        var rows = await (
            from line in context.QuoteLines
            join offer in context.SupplierOffers on line.OfferId equals offer.Id
            join vendor in vendors on line.VendorId equals vendor.Id
            where line.PartId == partId && offer.WithdrawnAt == null
            select new { Line = line, Offer = offer, vendor.Name }).AsNoTracking().ToListAsync(cancellationToken);
        var offers = new List<ComparedOffer>();
        foreach (var row in rows)
        {
            var (line, offer) = (row.Line, row.Offer);
            var packs = PurchaseMoney.PacksFor(quantity, line.PackSize);
            if (PurchaseMoney.Of(PriceOf(line), packs) is not { } amount)
            {
                continue;
            }

            var ordered = packs * line.PackSize;
            offers.Add(new ComparedOffer(
                Rank: null, ObstacleOf(offer, today), line.Id, offer.Id, offer.Reference,
                new NamedReference(line.VendorId, row.Name), line.VendorCode, offer.Currency, line.PackSize, line.PackPrice,
                line.DiscountPercent, line.TaxPercent, line.Carriage, line.DeliveryDays, offer.ValidFrom, offer.ValidUntil,
                packs, ordered, PurchaseMoney.UnitPrice(amount.Net, ordered), amount.Net, amount.Tax, amount.Gross));
        }

        var isRanked = offers.Where(offer => offer.Obstacle is null).Select(offer => offer.Currency).Distinct().Count() <= 1;
        var sorted = offers.OrderBy(offer => offer.Obstacle is not null).ThenBy(offer => offer.Currency, StringComparer.Ordinal)
            .ThenBy(offer => offer.UnitPrice).ThenBy(offer => offer.DeliveryDays ?? int.MaxValue)
            .ThenBy(offer => offer.QuoteLineId);
        return new PurchaseComparison(
            partId, facilityId, quantity, isRanked,
            [
                .. sorted.Select((offer, index) =>
                    isRanked && offer.Obstacle is null ? offer with { Rank = index + 1 } : offer),
            ]);
    }

    /// <summary>
    /// The vendor of the best offer. Without a ranking, the vendor that the part names, as long as it is the only one that
    /// works at the site.
    /// </summary>
    public static async Task<NamedReference?> ProposeVendorAsync(
        this ProteoDbContext context, Guid facilityId, Guid partId, decimal quantity, DateOnly today,
        CancellationToken cancellationToken)
    {
        var comparison = await context.CompareAsync(facilityId, partId, quantity, today, cancellationToken);
        if (comparison.Offers is [{ Rank: 1 } best, ..])
        {
            return best.Vendor;
        }

        var named = await context.VendorsIn(new AccessScope([facilityId]))
            .Where(row => row.IsActive && context.VendorParts.Any(link => link.VendorId == row.Id && link.PartId == partId))
            .OrderBy(row => row.Id).Take(2).Select(row => new NamedReference(row.Id, row.Name)).ToListAsync(cancellationToken);
        return named is [var only] ? only : null;
    }

    public static PurchasePrice PriceOf(QuoteLine line) => new(
        line.PackSize, line.PackPrice, line.DiscountPercent, line.TaxPercent, line.Carriage, line.DeliveryDays,
        line.VendorCode);

    /// <summary>The first and the last day count.</summary>
    public static OfferObstacle? ObstacleOf(SupplierOffer offer, DateOnly today) => today > offer.ValidUntil
        ? OfferObstacle.Expired
        : today < offer.ValidFrom ? OfferObstacle.NotYetValid : null;
}
