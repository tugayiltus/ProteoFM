using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>A bin with the store and the facility it belongs to.</summary>
/// <param name="IsOpen">False when the bin or its store takes nothing any more.</param>
internal sealed record StockPlace(Guid BinId, Guid WarehouseId, Guid FacilityId, bool IsOpen);

/// <summary>What a line of the ledger says beside its quantity.</summary>
internal sealed record MovementNote(
    Guid MovedBy, string? Reason = null, Guid? TransferId = null, Guid? ReturnsId = null, Guid? WorkOrderId = null);

/// <summary>
/// Writes the ledger together with the balance of the bin. Everybody takes the locks in the same order, so nobody waits in
/// a circle: the work, its reservations, the part, the stores, and the balances by part and bin.
/// </summary>
public sealed class StockLedger(ProteoDbContext context, EventRecorder events, TimeProvider clock)
{
    /// <summary>Holds a part as it is. Others move it at the same time, but nobody changes it.</summary>
    internal async Task<Part> HoldPartAsync(Guid id, CancellationToken cancellationToken) =>
        await context.Parts.FromSql($"SELECT * FROM org.parts WHERE id = {id} FOR SHARE").AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken) ?? throw FieldChecks.NotSupported("partId");

    /// <summary>Holds the stores of these bins, so that none of them closes while something comes in.</summary>
    internal async Task<Dictionary<Guid, StockPlace>> HoldPlacesAsync(
        IReadOnlyCollection<Guid> binIds, CancellationToken cancellationToken)
    {
        var ids = binIds.ToArray();
        await context.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM org.warehouses WHERE id IN (SELECT warehouse_id FROM org.bins WHERE id = ANY({ids}))
            ORDER BY id FOR SHARE
            """, cancellationToken);
        return await context.Bins.Where(row => ids.Contains(row.Id))
            .Join(context.Warehouses, bin => bin.WarehouseId, store => store.Id, (bin, store) => new StockPlace(
                bin.Id, store.Id, store.FacilityId, bin.IsActive && store.IsActive))
            .ToDictionaryAsync(place => place.BinId, cancellationToken);
    }

    /// <summary>
    /// Holds the balances of a part in these bins, to change their quantities. Refused when another system keeps one of them
    /// (ADR-0075). Whoever names a source needs the part or the store for itself, so none appears before this write ends.
    /// </summary>
    internal async Task<Dictionary<Guid, StockBalance>> HoldBalancesAsync(
        Part part, IReadOnlyCollection<StockPlace> places, CancellationToken cancellationToken) =>
        (await SourcesOfAsync(part, places, cancellationToken)).Count == 0
            ? await HoldReservableAsync(part, places, cancellationToken)
            : throw StockSources.KeptElsewhere();

    /// <summary>Holds the balances for a list of this source. Refused when one of them has no source or another one.</summary>
    internal async Task<Dictionary<Guid, StockBalance>> HoldImportedAsync(
        StockSource source, Part part, IReadOnlyCollection<StockPlace> places, CancellationToken cancellationToken)
    {
        var sources = await SourcesOfAsync(part, places, cancellationToken);
        return places.All(place => sources.TryGetValue(place.WarehouseId, out var row) && row.Id == source.Id)
            ? await HoldReservableAsync(part, places, cancellationToken)
            : throw StockSources.KeptElsewhere();
    }

    /// <summary>
    /// Holds the balances of a part in these bins without a change of what lies there. A bin that never had the part gets an
    /// empty one.
    /// </summary>
    internal async Task<Dictionary<Guid, StockBalance>> HoldReservableAsync(
        Part part, IReadOnlyCollection<StockPlace> places, CancellationToken cancellationToken)
    {
        foreach (var place in places.OrderBy(place => place.BinId))
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO org.stock_balances (id, tenant_id, part_id, bin_id, warehouse_id, facility_id, on_hand, reserved)
                VALUES ({Guid.CreateVersion7()}, {part.TenantId}, {part.Id}, {place.BinId}, {place.WarehouseId},
                    {place.FacilityId}, 0, 0)
                ON CONFLICT (tenant_id, part_id, bin_id) DO NOTHING
                """, cancellationToken);
        }

        var ids = places.Select(place => place.BinId).ToArray();
        return await context.StockBalances.FromSql(
            $"SELECT * FROM org.stock_balances WHERE part_id = {part.Id} AND bin_id = ANY({ids}) ORDER BY bin_id FOR UPDATE")
            .ToDictionaryAsync(row => row.BinId, cancellationToken);
    }

    private Task<Dictionary<Guid, StockSource>> SourcesOfAsync(
        Part part, IReadOnlyCollection<StockPlace> places, CancellationToken cancellationToken) =>
        context.SourcesOfAsync(part.Id, [.. places.Select(place => place.WarehouseId)], cancellationToken);

    /// <summary>Adds a line to the ledger and changes the balance that this transaction holds.</summary>
    /// <param name="part">The part, for its cost at this moment.</param>
    /// <param name="balance">The balance of the bin.</param>
    /// <param name="kind">What happened.</param>
    /// <param name="quantity">What the bin gains. Negative when something leaves it.</param>
    /// <param name="note">What else the line says.</param>
    internal StockMovement Move(
        Part part, StockBalance balance, StockMovementKind kind, decimal quantity, MovementNote note)
    {
        if (balance.OnHand + quantity > StockRules.LargestQuantity)
        {
            throw FieldChecks.NotSupported("quantity");
        }

        balance.OnHand += quantity;
        var now = Touch(balance);
        var movement = new StockMovement
        {
            Id = Guid.CreateVersion7(),
            TenantId = balance.TenantId,
            PartId = balance.PartId,
            BinId = balance.BinId,
            WarehouseId = balance.WarehouseId,
            FacilityId = balance.FacilityId,
            Kind = kind,
            Quantity = quantity,
            OnHandAfter = balance.OnHand,
            Reason = string.IsNullOrWhiteSpace(note.Reason) ? null : note.Reason.Trim(),
            TransferId = note.TransferId,
            ReturnsId = note.ReturnsId,
            WorkOrderId = note.WorkOrderId,
            UnitCost = part.UnitCost,
            Currency = part.Currency,
            MovedBy = note.MovedBy,
            MovedAt = now,
        };
        context.Add(movement);
        return movement;
    }

    /// <summary>Gives back what these reservations still hold. The caller holds them and their work.</summary>
    internal async Task ReleaseAsync(
        IReadOnlyCollection<StockReservation> rows, Guid userId, CancellationToken cancellationToken)
    {
        // One part after the other, and inside a part one bin after the other, as everybody else does.
        foreach (var ofPart in rows.GroupBy(row => row.PartId).OrderBy(group => group.Key))
        {
            var bins = ofPart.Select(row => row.BinId).Distinct().ToArray();
            var balances = await context.StockBalances.FromSql(
                $"""
                SELECT * FROM org.stock_balances WHERE part_id = {ofPart.Key} AND bin_id = ANY({bins})
                ORDER BY bin_id FOR UPDATE
                """)
                .ToDictionaryAsync(row => row.BinId, cancellationToken);
            foreach (var row in ofPart)
            {
                var balance = balances[row.BinId];
                balance.Reserved -= row.Remaining;
                row.Remaining = 0;
                row.ClosedAt = Touch(balance);
                events.Audit(
                    "stock.released", StockReservation.Subject, row.Id, userId, new { workOrderId = row.WorkOrderId });
            }
        }
    }

    /// <summary>Gives back everything that work still holds, because it has ended. The caller holds the work.</summary>
    internal async Task ReleaseForWorkAsync(Guid workOrderId, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await context.StockReservations.FromSql(
            $"""
            SELECT * FROM org.stock_reservations WHERE work_order_id = {workOrderId} AND closed_at IS NULL
            ORDER BY id FOR UPDATE
            """)
            .ToListAsync(cancellationToken);
        await ReleaseAsync(rows, userId, cancellationToken);
    }

    /// <summary>
    /// Asks the worker to look at these parts again, because less of them is on its way than before.
    /// </summary>
    internal async Task AskForCheckAsync(
        IReadOnlyCollection<Guid> partIds, Guid warehouseId, CancellationToken cancellationToken)
    {
        var ids = partIds.ToArray();
        var balances = await context.StockBalances.FromSql(
            $"""
            SELECT * FROM org.stock_balances WHERE part_id = ANY({ids}) AND warehouse_id = {warehouseId}
            ORDER BY part_id, bin_id FOR UPDATE
            """)
            .ToListAsync(cancellationToken);
        balances.ForEach(balance => Touch(balance));
    }

    /// <summary>Asks the worker to compare the store with the reorder point of the part.</summary>
    internal DateTimeOffset Touch(StockBalance balance)
    {
        var now = clock.GetUtcNow();
        balance.CheckDueAt ??= now;
        return now;
    }
}
