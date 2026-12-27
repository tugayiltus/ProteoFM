using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Purchasing;

/// <summary>
/// What is on its way to a store: requests that nobody ordered yet, and what orders in any state are still to bring. A draft
/// counts too, because somebody already takes care of the shortage.
/// </summary>
public sealed class PurchaseOpenOrders(ProteoDbContext context) : IOpenOrders
{
    public async Task<decimal> QuantityAsync(Guid partId, Guid warehouseId, CancellationToken cancellationToken)
    {
        var requested = await context.PurchaseRequests
            .Where(row => row.PartId == partId && row.WarehouseId == warehouseId && row.State == PurchaseRequestState.Open)
            .SumAsync(row => row.Quantity, cancellationToken);
        var lines = await context.CurrentLines().Where(line => line.PartId == partId && context.PurchaseOrders.Any(
            order => order.Id == line.OrderId && order.WarehouseId == warehouseId
                && order.State != PurchaseOrderState.Closed && order.State != PurchaseOrderState.Received))
            .Select(line => new { line.Id, line.Quantity }).ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync([.. lines.Select(line => line.Id)], cancellationToken);
        return requested + lines.Sum(line => line.Quantity - received.GetValueOrDefault(line.Id));
    }
}

/// <summary>
/// The value of the goods that a vendor delivered, without tax and less what went back. An order that has not arrived costs
/// nothing yet.
/// </summary>
public sealed class PurchaseSpending(ProteoDbContext context) : IVendorSpending
{
    public async Task<IReadOnlyList<VendorAmount>> SinceAsync(
        Guid vendorId, IReadOnlyCollection<Guid>? facilityIds, DateOnly from, CancellationToken cancellationToken)
    {
        var start = WorkingTime.ToUtc(from, minute: 0, await context.FindOrganizationZoneAsync(cancellationToken));
        var sites = facilityIds?.ToArray();
        var delivered = await context.PurchaseReceiptLines
            .Where(row => (sites == null || sites.Contains(row.FacilityId))
                && context.PurchaseOrders.Any(order => order.Id == row.OrderId && order.VendorId == vendorId)
                && context.PurchaseReceipts.Any(receipt => receipt.Id == row.ReceiptId && receipt.RecordedAt >= start))
            .GroupBy(row => row.OrderLineId)
            .Select(group => new { group.Key, Quantity = group.Sum(row => row.Quantity) })
            .ToDictionaryAsync(row => row.Key, row => row.Quantity, cancellationToken);
        var ids = delivered.Keys.ToArray();
        var lines = await context.PurchaseOrderLines.Where(line => ids.Contains(line.Id))
            .Join(
                context.PurchaseOrderVersions, line => new { line.OrderId, Number = line.VersionNumber },
                version => new { version.OrderId, version.Number },
                (line, version) => new { line.Id, line.Net, line.Quantity, version.Currency })
            .ToListAsync(cancellationToken);
        return
        [
            .. lines.GroupBy(line => line.Currency, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new VendorAmount(
                    group.Key, group.Sum(line => PurchaseMoney.Share(line.Net, delivered[line.Id], line.Quantity))))
                .Where(amount => amount.Amount != 0),
        ];
    }
}
