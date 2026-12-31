using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// Turns an order of an outside system into a draft here. A person still submits it and another one approves it. The next
/// version of the same outside order changes that draft and never makes a second order.
/// </summary>
public sealed class OrderInbox(ProteoDbContext context, PurchaseOrderService orders)
{
    internal async Task ApplyAsync(
        InboxEvent entry, Guid madeBy, OutsideOrder content, CancellationToken cancellationToken)
    {
        var order = await TranslateAsync(entry, content, cancellationToken);
        var view = new PurchaseView([], madeBy);
        var earlier = await context.InboxEvents.AsNoTracking()
            .Where(row => row.SourceSystem == entry.SourceSystem && row.Kind == InboxKind.Order
                && row.ExternalKey == entry.ExternalKey && row.PurchaseOrderId != null)
            .OrderByDescending(row => row.ExternalVersion).FirstOrDefaultAsync(cancellationToken);
        var written = earlier is null
            ? await orders.AddFromOutsideAsync(entry.TenantId, order, view, cancellationToken)
            : await orders.ChangeFromOutsideAsync(
                earlier.PurchaseOrderId!.Value, order, earlier.PurchaseOrderVersion!.Value, view, cancellationToken);
        entry.PurchaseOrderId = written.Id;
        entry.PurchaseOrderVersion = written.Version;
    }

    private async Task<NewPurchaseOrder> TranslateAsync(
        InboxEvent entry, OutsideOrder content, CancellationToken cancellationToken)
    {
        var warehouseId = await PartInbox.FindWarehouseAsync(
            context, entry.FacilityId, content.WarehouseCode, "order.warehouseCode", cancellationToken);
        var vendorId = await PartInbox.FindSupplierAsync(
            context, entry.FacilityId, content.SupplierCode, "order.supplierCode", cancellationToken);
        var known = await context.QuickParts.AsNoTracking()
            .Where(row => row.SourceSystem == entry.SourceSystem && row.WarehouseId == warehouseId && row.VendorId == vendorId)
            .ToListAsync(cancellationToken);
        return new NewPurchaseOrder(
            entry.FacilityId, warehouseId, vendorId, content.Currency, content.DeliveryAddress, content.InvoiceAddress,
            await TranslateAsync(content.Lines ?? [], known, cancellationToken), Note: content.Note);
    }

    /// <summary>
    /// A code of the catalogue decides which of two similar parts is meant. Our own number has to agree with it, and a line
    /// with only our number gets the code of the store, so that the supplier always reads the right one.
    /// </summary>
    private async Task<List<NewPurchaseOrderLine>> TranslateAsync(
        IReadOnlyList<OutsideOrderLine> lines, List<QuickPart> known, CancellationToken cancellationToken)
    {
        var numbers = lines.Select(line => line?.Sku).OfType<string>().Distinct().ToList();
        var parts = await context.Parts.Where(row => numbers.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, row => row.Id, StringComparer.Ordinal, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var translated = new List<NewPurchaseOrderLine>();
        for (var index = 0; index < lines.Count; index++)
        {
            var (line, field) = (lines[index], $"order.lines[{index}]");
            var partId = line?.Sku is { } sku && parts.TryGetValue(sku, out var found) ? found : (Guid?)null;
            var quick = line?.Code is { } code
                ? known.Find(row => row.OutsideCode == code)
                : known.Find(row => row.PartId == partId);
            if (line?.Code is not null && quick is null)
            {
                errors[$"{field}.code"] = ["not_supported"];
            }
            else if ((line?.Sku ?? line?.Code) is null)
            {
                errors[$"{field}.sku"] = ["required"];
            }
            else if (line!.Sku is not null && (partId is null || (quick is not null && quick.PartId != partId)))
            {
                errors[$"{field}.sku"] = ["not_supported"];
            }
            else if (line.Price is null && quick is null)
            {
                errors[$"{field}.price"] = ["required"];
            }
            else
            {
                translated.Add(new NewPurchaseOrderLine(
                    quick?.PartId ?? partId!.Value, line.Quantity, QuoteLineId: line.Price is null ? quick!.QuoteLineId : null,
                    Price: line.Price is { } price ? price with { VendorCode = quick?.OutsideCode ?? price.VendorCode } : null));
            }
        }

        RejectedException.ThrowIfAny(errors);
        return translated;
    }
}
