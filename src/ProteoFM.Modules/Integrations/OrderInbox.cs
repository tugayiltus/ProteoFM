using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;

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
        var order = await TranslateAsync(entry.FacilityId, content, cancellationToken);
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
        Guid facilityId, OutsideOrder content, CancellationToken cancellationToken)
    {
        var warehouseId = await context.Warehouses
            .Where(row => row.FacilityId == facilityId && row.Code == content.WarehouseCode && row.IsActive)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw FieldChecks.NotSupported("order.warehouseCode");
        var vendorId = await context.VendorsIn(new AccessScope([facilityId]))
            .Where(row => row.ExternalCode != null && row.ExternalCode == content.SupplierCode && row.IsActive)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw FieldChecks.NotSupported("order.supplierCode");
        return new NewPurchaseOrder(
            facilityId, warehouseId, vendorId, content.Currency, content.DeliveryAddress, content.InvoiceAddress,
            await TranslateAsync(content.Lines ?? [], cancellationToken), Note: content.Note);
    }

    private async Task<List<NewPurchaseOrderLine>> TranslateAsync(
        IReadOnlyList<OutsideOrderLine> lines, CancellationToken cancellationToken)
    {
        var numbers = lines.Select(line => line?.Sku).OfType<string>().Distinct().ToList();
        var parts = await context.Parts.Where(row => numbers.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, row => row.Id, StringComparer.Ordinal, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var translated = new List<NewPurchaseOrderLine>();
        for (var index = 0; index < lines.Count; index++)
        {
            if (lines[index] is { Sku: { } sku, Price: { } price } line && parts.TryGetValue(sku, out var partId))
            {
                translated.Add(new NewPurchaseOrderLine(partId, line.Quantity, Price: price));
            }
            else
            {
                errors[$"order.lines[{index}].sku"] = ["not_supported"];
            }
        }

        RejectedException.ThrowIfAny(errors);
        return translated;
    }
}
