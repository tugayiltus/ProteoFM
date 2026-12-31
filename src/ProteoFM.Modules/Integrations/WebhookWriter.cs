using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Integrations;

/// <summary>What the receiver reads.</summary>
/// <param name="Id">The same in every attempt.</param>
/// <param name="Type">What happened.</param>
/// <param name="SourceSystem">The name of the receiver here.</param>
/// <param name="CreatedAt">When it happened.</param>
/// <param name="Order">The order, or empty for a test.</param>
internal sealed record WebhookMessage(
    Guid Id, WebhookEvent Type, string SourceSystem, DateTimeOffset CreatedAt, WebhookOrder? Order);

/// <summary>An order without its prices.</summary>
internal sealed record WebhookOrder(
    Guid Id, string Number, int Version, string? ExternalKey, Guid FacilityId, string WarehouseCode, string? SupplierCode,
    IReadOnlyList<WebhookOrderLine> Lines);

/// <param name="Code">The number of the supplier for the part.</param>
internal sealed record WebhookOrderLine(int Position, string Sku, string? Code, decimal Quantity, PartUnit Unit);

internal sealed record DeliveryEvent(Guid DeliveryId);

/// <summary>Writes messages down in the transaction of the change that they tell about. The worker sends them.</summary>
public sealed class WebhookWriter(ProteoDbContext context, EventRecorder events, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Format =
        new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>For each open connection that asked for the event and has the site of the order.</summary>
    internal async Task TellAsync(WebhookEvent type, PurchaseOrder order, CancellationToken cancellationToken)
    {
        var name = type.ToString();
        var now = clock.GetUtcNow();
        var connectors = await context.Connectors.AsNoTracking()
            .Where(row => row.RevokedAt == null && row.ValidUntil > now && row.WebhookEvents.Contains(name)
                && row.FacilityIds.Contains(order.FacilityId))
            .ToListAsync(cancellationToken);
        foreach (var connector in connectors)
        {
            Add(connector, type, await DescribeAsync(connector.SourceSystem, order, cancellationToken));
        }
    }

    internal Delivery Add(Connector connector, WebhookEvent type, WebhookOrder? order)
    {
        var (id, now) = (Guid.CreateVersion7(), clock.GetUtcNow());
        var delivery = new Delivery
        {
            Id = id,
            TenantId = connector.TenantId,
            ConnectorId = connector.Id,
            EventType = type,
            Payload = JsonSerializer.Serialize(new WebhookMessage(id, type, connector.SourceSystem, now, order), Format),
            CreatedAt = now,
        };
        context.Add(delivery);
        Request(events, delivery);
        return delivery;
    }

    internal static void Repeat(EventRecorder events, Delivery delivery)
    {
        delivery.State = DeliveryState.Waiting;
        delivery.NextTryAt = null;
        delivery.Version++;
        Request(events, delivery);
    }

    private static void Request(EventRecorder events, Delivery delivery) => events.Publish(
        WebhookDelivery.RequestedEvent, $"delivery:{delivery.Id}:{delivery.Version}", new DeliveryEvent(delivery.Id));

    private async Task<WebhookOrder> DescribeAsync(
        string sourceSystem, PurchaseOrder order, CancellationToken cancellationToken)
    {
        // A later version can be a draft that nobody approved. Outside only the version counts that the supplier got.
        var version = order.SentVersion
            ?? throw new InvalidOperationException($"The order {order.Id} was not sent, so nobody outside is told about it.");
        var warehouse = await context.Warehouses.Where(row => row.Id == order.WarehouseId).Select(row => row.Code)
            .SingleAsync(cancellationToken);
        var supplier = await context.Vendors.Where(row => row.Id == order.VendorId).Select(row => row.ExternalCode)
            .SingleAsync(cancellationToken);
        var key = await context.InboxEvents
            .Where(row => row.SourceSystem == sourceSystem && row.PurchaseOrderId == order.Id)
            .Select(row => row.ExternalKey).FirstOrDefaultAsync(cancellationToken);
        var lines = await context.PurchaseOrderLines
            .Where(row => row.OrderId == order.Id && row.VersionNumber == version).OrderBy(row => row.Position)
            .Select(row => new WebhookOrderLine(row.Position, row.Sku, row.VendorCode, row.Quantity, row.Unit))
            .ToListAsync(cancellationToken);
        return new WebhookOrder(
            order.Id, order.Number, version, key, order.FacilityId, warehouse, supplier, lines);
    }
}
