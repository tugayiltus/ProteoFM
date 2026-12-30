using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Parts;

/// <summary>A time in which several works happen at one site, such as a planned standstill.</summary>
/// <param name="AssetId">Only the work on this asset.</param>
public sealed record NeedWindow(Guid FacilityId, DateTimeOffset From, DateTimeOffset Until, Guid? AssetId = null);

/// <summary>What the works of the window need of one part together.</summary>
/// <param name="Needed">The need and the spare parts of all these works.</param>
/// <param name="Reserved">What these works hold.</param>
/// <param name="Used">What was already issued to them.</param>
/// <param name="Available">What is free in the stores of the site.</param>
/// <param name="Missing">What neither these works hold nor the free stock covers. No delivery makes it smaller.</param>
public sealed record WindowNeed(
    Guid PartId, string Sku, string Name, PartUnit Unit, decimal Needed, decimal Reserved, decimal Used, decimal Available,
    decimal Missing, IReadOnlyList<WindowNeedWork> Works, IReadOnlyList<WindowNeedStore> Stores);

public sealed record WindowNeedWork(Guid Id, string Number, decimal Needed);

/// <param name="Reserved">What the works of the window hold here.</param>
/// <param name="OnOrder">What a vendor still has to bring and is not late with.</param>
/// <param name="ExpectedOn">The first day on which one of these deliveries is expected. Null when nobody knows a day.</param>
/// <param name="Overdue">What should have arrived before today. Nobody can count on it.</param>
public sealed record WindowNeedStore(
    Guid WarehouseId, string Name, decimal Reserved, decimal Available, decimal OnOrder, DateOnly? ExpectedOn,
    decimal Overdue);

/// <summary>
/// Adds up what several works need in the same window. Two works that would each find enough parts can still miss some
/// together. It reads only: a person asks for a purchase.
/// </summary>
public sealed class WindowNeedService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, TimeProvider clock)
{
    /// <summary>A window is a standstill and no year plan.</summary>
    private static readonly TimeSpan LongestWindow = TimeSpan.FromDays(92);

    /// <param name="window">Work counts when it is due in it, or when a person has time for it in it.</param>
    public Task<IReadOnlyList<WindowNeed>> ReadAsync(
        ActiveSession active, NeedWindow window, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(window);
        if (window.Until <= window.From || window.Until - window.From > LongestWindow)
        {
            throw FieldChecks.NotSupported("until");
        }

        return access.ExecuteForMemberAsync<IReadOnlyList<WindowNeed>>(active, async (grants, token) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.ViewStock, window.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var works = await WorksAsync(workOrders.Visible(grants, active.UserId), window, token);
            var needs = new List<(WorkOrder Work, PartSupply Supply)>();
            foreach (var work in works)
            {
                needs.AddRange((await context.FindSuppliesAsync(work, token)).Select(supply => (work, supply)));
            }

            return await DescribeAsync(window.FacilityId, needs, token);
        }, cancellationToken);
    }

    private Task<List<WorkOrder>> WorksAsync(
        IQueryable<WorkOrder> visible, NeedWindow window, CancellationToken cancellationToken)
    {
        var from = window.From.ToUniversalTime();
        var until = window.Until.ToUniversalTime();
        return visible.Where(row => row.FacilityId == window.FacilityId && row.SampleSetId == null
                && (window.AssetId == null || row.AssetId == window.AssetId)
                && row.Status != WorkOrderStatus.Closed && row.Status != WorkOrderStatus.Cancelled
                && row.Status != WorkOrderStatus.Rejected && row.Status != WorkOrderStatus.PendingApproval
                && context.PartNeeds.Any(need => need.WorkOrderId == row.Id && need.Quantity > 0)
                && ((row.DueAt >= from && row.DueAt < until) || context.Bookings.Any(booking =>
                    booking.WorkOrderId == row.Id && booking.ReleasedAt == null && booking.StartsAt < until
                    && booking.EndsAt > from)))
            .OrderBy(row => row.Id).AsNoTracking().ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<WindowNeed>> DescribeAsync(
        Guid facilityId, List<(WorkOrder Work, PartSupply Supply)> needs, CancellationToken cancellationToken)
    {
        needs.RemoveAll(need => need.Supply.Needed == 0);
        var partIds = needs.Select(need => need.Supply.PartId).Distinct().ToArray();
        var workIds = needs.Select(need => need.Work.Id).Distinct().ToArray();
        var parts = await context.Parts.Where(row => partIds.Contains(row.Id)).OrderBy(row => row.Sku)
            .Select(row => new { row.Id, row.Sku, row.Name, row.Unit }).ToListAsync(cancellationToken);
        var stores = await context.Warehouses.Where(row => row.FacilityId == facilityId)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new { row.Id, row.Name })
            .ToListAsync(cancellationToken);
        var balances = await context.StockBalances
            .Where(row => row.FacilityId == facilityId && partIds.Contains(row.PartId))
            .GroupBy(row => new { row.PartId, row.WarehouseId })
            .Select(group => new { group.Key, Free = group.Sum(row => row.OnHand - row.Reserved) })
            .ToDictionaryAsync(row => (row.Key.PartId, row.Key.WarehouseId), row => row.Free, cancellationToken);
        var held = await context.StockReservations
            .Where(row => workIds.Contains(row.WorkOrderId) && row.ClosedAt == null)
            .GroupBy(row => new { row.PartId, row.WarehouseId })
            .Select(group => new { group.Key, Held = group.Sum(row => row.Remaining) })
            .ToDictionaryAsync(row => (row.Key.PartId, row.Key.WarehouseId), row => row.Held, cancellationToken);
        var deliveries = await DeliveriesAsync(facilityId, partIds, cancellationToken);
        var today = await context.TodayAsync(clock, cancellationToken);
        return
        [
            .. parts.Select(part =>
            {
                var own = needs.Where(need => need.Supply.PartId == part.Id).ToList();
                var free = own[0].Supply.Free;
                return new WindowNeed(
                    part.Id, part.Sku, part.Name, part.Unit,
                    own.Sum(need => PartSupply.Wanted(need.Supply.Needed, need.Supply.Spare)),
                    own.Sum(need => need.Supply.Held), own.Sum(need => need.Supply.Used), free,
                    Math.Max(0, own.Sum(need => need.Supply.NotReserved) - free),
                    [
                        .. own.Select(need => new WindowNeedWork(
                            need.Work.Id, need.Work.Number, PartSupply.Wanted(need.Supply.Needed, need.Supply.Spare))),
                    ],
                    [
                        .. stores.Select(store =>
                        {
                            var coming = deliveries[(part.Id, store.Id)].ToLookup(row => row.ExpectedOn < today);
                            return new WindowNeedStore(
                                store.Id, store.Name, held.GetValueOrDefault((part.Id, store.Id)),
                                balances.GetValueOrDefault((part.Id, store.Id)), coming[false].Sum(row => row.Quantity),
                                coming[false].Min(row => row.ExpectedOn), coming[true].Sum(row => row.Quantity));
                        }).Where(store => store.Reserved != 0 || store.Available != 0 || store.OnOrder != 0
                            || store.Overdue != 0),
                    ]);
            }),
        ];
    }

    /// <summary>
    /// What vendors still have to bring. Only orders that were sent count, because nothing comes for a draft. The day is
    /// what the vendor said last, otherwise the time of delivery that the line was ordered with.
    /// </summary>
    private async Task<ILookup<(Guid PartId, Guid WarehouseId), Delivery>> DeliveriesAsync(
        Guid facilityId, Guid[] partIds, CancellationToken cancellationToken)
    {
        var lines = await context.CurrentLines().Where(line => partIds.Contains(line.PartId))
            .Join(
                context.PurchaseOrders.Where(order => order.FacilityId == facilityId
                    && order.SentVersion == order.CurrentVersion
                    && (order.State == PurchaseOrderState.Sent || order.State == PurchaseOrderState.Accepted
                        || order.State == PurchaseOrderState.PartlyReceived)),
                line => line.OrderId, order => order.Id,
                (line, order) => new
                {
                    line.Id,
                    line.PartId,
                    line.Quantity,
                    line.DeliveryDays,
                    order.WarehouseId,
                    order.SentAt,
                    Said = context.PurchaseOrderUpdates
                        .Where(update => update.OrderId == order.Id && update.VersionNumber == order.CurrentVersion
                            && update.ExpectedOn != null)
                        .OrderByDescending(update => update.RecordedAt).ThenByDescending(update => update.Id)
                        .Select(update => update.ExpectedOn).FirstOrDefault(),
                })
            .ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync([.. lines.Select(line => line.Id)], cancellationToken);
        var zone = await context.FindOrganizationZoneAsync(cancellationToken);
        return lines.Select(line => (
                Key: (line.PartId, line.WarehouseId),
                Delivery: new Delivery(
                    line.Quantity - received.GetValueOrDefault(line.Id),
                    line.Said ?? (line.SentAt is { } sent && line.DeliveryDays is { } days
                        ? zone.DayOf(sent).AddDays(days)
                        : null))))
            .Where(line => line.Delivery.Quantity > 0)
            .ToLookup(line => line.Key, line => line.Delivery);
    }

    private sealed record Delivery(decimal Quantity, DateOnly? ExpectedOn);
}
