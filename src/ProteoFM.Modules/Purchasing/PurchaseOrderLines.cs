using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Purchasing;

/// <param name="Quantity">In the unit of the part, always whole packs.</param>
/// <param name="RequestId">The request that the line fulfils. Another order cannot take it any more.</param>
/// <param name="QuoteLineId">The offer whose price is copied. Then the line names no price of its own.</param>
/// <param name="Price">A price that somebody typed in.</param>
public sealed record NewPurchaseOrderLine(
    [property: JsonRequired] Guid PartId, [property: JsonRequired] decimal Quantity, Guid? RequestId = null,
    Guid? QuoteLineId = null, PurchasePrice? Price = null);

/// <summary>Writes the lines of a draft, with their prices, their requests and the totals of the version.</summary>
public sealed class PurchaseOrderLines(ProteoDbContext context, TimeProvider clock)
{
    private const int MostLines = 200;

    internal static void Check(Dictionary<string, string[]> errors, IReadOnlyList<NewPurchaseOrderLine> lines)
    {
        if (lines is not { Count: > 0 })
        {
            errors["lines"] = ["required"];
            return;
        }

        var requests = lines.Select(line => line.RequestId).OfType<Guid>().ToList();
        if (lines.Count > MostLines || requests.Distinct().Count() != requests.Count)
        {
            errors["lines"] = ["not_supported"];
        }

        for (var index = 0; index < lines.Count; index++)
        {
            if (lines[index].QuoteLineId is null == lines[index].Price is null)
            {
                errors[$"lines[{index}].price"] = [lines[index].Price is null ? "required" : "not_supported"];
            }

            errors.CheckOptionalText($"lines[{index}].vendorCode", lines[index].Price?.VendorCode, Lengths.Name);
        }
    }

    /// <summary>Replaces the lines of a draft that this transaction holds.</summary>
    internal async Task ReplaceAsync(
        PurchaseOrder order, PurchaseOrderVersion version, IReadOnlyList<NewPurchaseOrderLine> lines, PurchaseView view,
        CancellationToken cancellationToken)
    {
        // A price that the order already has stays, also when its offer has ended since.
        var before = await context.PurchaseOrderLines.AsNoTracking()
            .Where(line => line.OrderId == order.Id && line.VersionNumber == version.Number && line.QuoteLineId != null)
            .ToListAsync(cancellationToken);
        await context.PurchaseOrderLines
            .Where(line => line.OrderId == order.Id && line.VersionNumber == version.Number)
            .ExecuteDeleteAsync(cancellationToken);
        await TakeRequestsAsync(order, lines, view, cancellationToken);
        var parts = await HoldPartsAsync(lines, cancellationToken);
        var quoted = await FindQuotesAsync(order, version, lines, cancellationToken);
        var today = await context.TodayAsync(clock, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        (version.NetTotal, version.TaxTotal, version.GrossTotal) = (0, 0, 0);
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var part = parts[line.PartId];
            var kept = before.Find(row => row.QuoteLineId == line.QuoteLineId && row.PartId == line.PartId);
            var price = line.Price
                ?? (kept is not null
                    ? PurchaseOrderReader.PriceOf(kept)
                    : ChoosePrice(quoted.GetValueOrDefault(line.QuoteLineId!.Value), line.PartId, index, today));
            errors.CheckPrice($"lines[{index}].", price, part.Unit);
            errors.CheckQuantity($"lines[{index}].quantity", line.Quantity, part.Unit);
            RejectedException.ThrowIfAny(errors);
            if (line.Quantity % price.PackSize != 0)
            {
                throw FieldChecks.NotSupported($"lines[{index}].quantity");
            }

            var amount = PurchaseMoney.Of(price, line.Quantity / price.PackSize)
                ?? throw FieldChecks.NotSupported($"lines[{index}].quantity");
            Add(order, version, index + 1, part, line, price, amount);
        }
    }

    /// <summary>The next version starts as the one before it.</summary>
    internal async Task CopyAsync(
        PurchaseOrderVersion from, PurchaseOrderVersion to, CancellationToken cancellationToken)
    {
        var lines = await context.PurchaseOrderLines.AsNoTracking()
            .Where(line => line.OrderId == from.OrderId && line.VersionNumber == from.Number)
            .ToListAsync(cancellationToken);
        context.AddRange(lines.Select(line => new PurchaseOrderLine
        {
            Id = Guid.CreateVersion7(),
            TenantId = line.TenantId,
            OrderId = line.OrderId,
            VersionNumber = to.Number,
            Position = line.Position,
            PartId = line.PartId,
            Sku = line.Sku,
            PartName = line.PartName,
            Unit = line.Unit,
            RequestId = line.RequestId,
            QuoteLineId = line.QuoteLineId,
            VendorCode = line.VendorCode,
            Quantity = line.Quantity,
            PackSize = line.PackSize,
            PackPrice = line.PackPrice,
            DiscountPercent = line.DiscountPercent,
            TaxPercent = line.TaxPercent,
            Carriage = line.Carriage,
            DeliveryDays = line.DeliveryDays,
            Net = line.Net,
            Tax = line.Tax,
            Gross = line.Gross,
        }));
    }

    /// <summary>Opens the requests again for which nothing arrived, so that another order can take them.</summary>
    internal async Task ReleaseRequestsAsync(PurchaseOrder order, CancellationToken cancellationToken)
    {
        var lines = await context.PurchaseOrderLines
            .Where(line => line.OrderId == order.Id && line.VersionNumber == order.CurrentVersion && line.RequestId != null)
            .Select(line => new { line.Id, line.RequestId }).ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync([.. lines.Select(line => line.Id)], cancellationToken);
        var untouched = lines.Where(line => received.GetValueOrDefault(line.Id) == 0)
            .Select(line => line.RequestId).ToHashSet();
        foreach (var request in await HoldRequestsAsync(order.Id, [], cancellationToken))
        {
            if (untouched.Contains(request.Id))
            {
                Release(request);
            }
        }
    }

    private static void Release(PurchaseRequest request)
    {
        request.State = PurchaseRequestState.Open;
        request.OrderId = null;
        request.Version++;
    }

    private Task<List<PurchaseRequest>> HoldRequestsAsync(
        Guid orderId, Guid[] ids, CancellationToken cancellationToken) =>
        context.PurchaseRequests.FromSql(
            $"SELECT * FROM org.purchase_requests WHERE id = ANY({ids}) OR order_id = {orderId} ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);

    /// <summary>One order takes a request. Whoever comes second finds it taken.</summary>
    private async Task TakeRequestsAsync(
        PurchaseOrder order, IReadOnlyList<NewPurchaseOrderLine> lines, PurchaseView view,
        CancellationToken cancellationToken)
    {
        var wanted = lines.Where(line => line.RequestId is not null).ToDictionary(line => line.RequestId!.Value);
        var ids = wanted.Keys.ToArray();
        var held = await HoldRequestsAsync(order.Id, ids, cancellationToken);
        var handled = await context.RequestsHandledBy(view).Where(row => ids.Contains(row.Id)).Select(row => row.Id)
            .ToListAsync(cancellationToken);
        foreach (var id in ids)
        {
            var request = held.Find(row => row.Id == id);
            var line = wanted[id];
            if (request is null || (request.OrderId != order.Id && !handled.Contains(id))
                || request.FacilityId != order.FacilityId || request.PartId != line.PartId
                || line.Quantity < request.Quantity)
            {
                throw FieldChecks.NotSupported($"lines[{lines.ToList().IndexOf(line)}].requestId");
            }

            if (request.OrderId == order.Id)
            {
                continue;
            }

            if (request.State != PurchaseRequestState.Open)
            {
                throw PurchaseRefusals.RequestTaken();
            }

            request.State = PurchaseRequestState.Ordered;
            request.OrderId = order.Id;
            request.Version++;
        }

        held.Where(row => row.OrderId == order.Id && !wanted.ContainsKey(row.Id)).ToList().ForEach(Release);
    }

    private async Task<Dictionary<Guid, Part>> HoldPartsAsync(
        IReadOnlyList<NewPurchaseOrderLine> lines, CancellationToken cancellationToken)
    {
        var ids = lines.Select(line => line.PartId).Distinct().ToArray();
        var parts = await context.Parts.FromSql($"SELECT * FROM org.parts WHERE id = ANY({ids}) ORDER BY id FOR SHARE")
            .AsNoTracking().ToDictionaryAsync(row => row.Id, cancellationToken);
        for (var index = 0; index < lines.Count; index++)
        {
            if (!parts.TryGetValue(lines[index].PartId, out var part))
            {
                throw FieldChecks.NotSupported($"lines[{index}].partId");
            }

            StockService.RequireActive(part);
        }

        return parts;
    }

    private sealed record Quoted(QuoteLine Line, SupplierOffer Offer);

    /// <summary>The offers of the vendor of this order, in the currency of this version.</summary>
    private async Task<Dictionary<Guid, Quoted>> FindQuotesAsync(
        PurchaseOrder order, PurchaseOrderVersion version, IReadOnlyList<NewPurchaseOrderLine> lines,
        CancellationToken cancellationToken)
    {
        var ids = lines.Select(line => line.QuoteLineId).OfType<Guid>().ToArray();
        return await context.QuoteLines.AsNoTracking()
            .Where(line => ids.Contains(line.Id) && line.VendorId == order.VendorId)
            .Join(
                context.SupplierOffers.AsNoTracking().Where(offer => offer.Currency == version.Currency),
                line => line.OfferId, offer => offer.Id, (line, offer) => new Quoted(line, offer))
            .ToDictionaryAsync(row => row.Line.Id, cancellationToken);
    }

    private static PurchasePrice ChoosePrice(Quoted? quoted, Guid partId, int index, DateOnly today)
    {
        if (quoted is null || quoted.Line.PartId != partId)
        {
            throw FieldChecks.NotSupported($"lines[{index}].quoteLineId");
        }

        return quoted.Offer.WithdrawnAt is null && SupplierPrices.ObstacleOf(quoted.Offer, today) is null
            ? SupplierPrices.PriceOf(quoted.Line)
            : throw PurchaseRefusals.OfferExpired();
    }

    private void Add(
        PurchaseOrder order, PurchaseOrderVersion version, int position, Part part, NewPurchaseOrderLine line,
        PurchasePrice price, PurchaseAmount amount)
    {
        version.NetTotal += amount.Net;
        version.TaxTotal += amount.Tax;
        version.GrossTotal += amount.Gross;
        context.Add(new PurchaseOrderLine
        {
            Id = Guid.CreateVersion7(),
            TenantId = order.TenantId,
            OrderId = order.Id,
            VersionNumber = version.Number,
            Position = position,
            PartId = part.Id,
            Sku = part.Sku,
            PartName = part.Name,
            Unit = part.Unit,
            RequestId = line.RequestId,
            QuoteLineId = line.QuoteLineId,
            VendorCode = string.IsNullOrWhiteSpace(price.VendorCode) ? null : price.VendorCode.Trim(),
            Quantity = line.Quantity,
            PackSize = price.PackSize,
            PackPrice = price.PackPrice,
            DiscountPercent = price.DiscountPercent,
            TaxPercent = price.TaxPercent,
            Carriage = price.Carriage,
            DeliveryDays = price.DeliveryDays,
            Net = amount.Net,
            Tax = amount.Tax,
            Gross = amount.Gross,
        });
    }
}
