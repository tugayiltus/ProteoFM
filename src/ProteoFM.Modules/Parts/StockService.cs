using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>
/// Receives, moves and counts parts. Each of them has its own right. The ledger and the balance change together or not at
/// all.
/// </summary>
public sealed class StockService(
    ProteoDbContext context, OrganizationAccess access, StockLedger ledger, StockQueries queries,
    IdempotencyGuard idempotency, EventRecorder events)
{
    public Task<StockChange> ReceiveAsync(
        ActiveSession active, StockReceipt receipt, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(receipt);
        CheckReason(receipt.Reason);
        return WriteAsync(active, Permission.ReceiveStock, key, location, async (scope, token) =>
        {
            var part = await ledger.HoldPartAsync(receipt.PartId, token);
            RequireActive(part);
            StockRules.RequireQuantity("quantity", receipt.Quantity, part.Unit);
            var places = await ledger.HoldPlacesAsync([receipt.BinId], token);
            var place = PlaceOf(places, receipt.BinId, scope, "binId");
            RequireOpen(place);
            var balance = (await ledger.HoldBalancesAsync(part, [place], token))[place.BinId];
            return (balance, ledger.Move(
                part, balance, StockMovementKind.Receipt, receipt.Quantity,
                new MovementNote(active.UserId, receipt.Reason)));
        }, cancellationToken);
    }

    /// <summary>Two lines with one number: out of one bin and into another one. The person needs the right at both.</summary>
    public Task<StockChange> TransferAsync(
        ActiveSession active, StockTransfer transfer, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(transfer);
        CheckReason(transfer.Reason);
        return transfer.FromBinId == transfer.ToBinId
            ? throw FieldChecks.NotSupported("toBinId")
            : WriteAsync(active, Permission.TransferStock, key, location, async (scope, token) =>
            {
                var part = await ledger.HoldPartAsync(transfer.PartId, token);
                StockRules.RequireQuantity("quantity", transfer.Quantity, part.Unit);
                var places = await ledger.HoldPlacesAsync([transfer.FromBinId, transfer.ToBinId], token);
                var from = PlaceOf(places, transfer.FromBinId, scope, "fromBinId");
                var to = PlaceOf(places, transfer.ToBinId, scope, "toBinId");
                RequireOpen(to);
                var balances = await ledger.HoldBalancesAsync(part, [from, to], token);
                RequireAvailable(balances[from.BinId], transfer.Quantity);
                var note = new MovementNote(active.UserId, transfer.Reason, TransferId: Guid.CreateVersion7());
                ledger.Move(part, balances[from.BinId], StockMovementKind.TransferOut, -transfer.Quantity, note);
                var taken = ledger.Move(
                    part, balances[to.BinId], StockMovementKind.TransferIn, transfer.Quantity, note);
                return (balances[to.BinId], taken);
            }, cancellationToken);
    }

    /// <summary>
    /// Writes the difference between the count and the ledger, with its reason. A count below what is reserved is refused:
    /// somebody has to release a reservation first.
    /// </summary>
    public Task<StockChange> CountAsync(
        ActiveSession active, StockCount count, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(count);
        CheckReason(count.Reason);
        return WriteAsync(active, Permission.CountStock, key, location, async (scope, token) =>
        {
            var part = await ledger.HoldPartAsync(count.PartId, token);
            StockRules.RequireQuantity("counted", count.Counted, part.Unit, mayBeZero: true);
            var places = await ledger.HoldPlacesAsync([count.BinId], token);
            var place = PlaceOf(places, count.BinId, scope, "binId");
            var balance = (await ledger.HoldBalancesAsync(part, [place], token))[place.BinId];
            var difference = count.Counted - balance.OnHand;
            if (difference == 0)
            {
                events.Audit("stock.counted", Part.Subject, part.Id, active.UserId, new { binId = place.BinId });
                return (balance, null);
            }

            if (difference > 0)
            {
                RequireOpen(place);
            }

            if (string.IsNullOrWhiteSpace(count.Reason))
            {
                var errors = new Dictionary<string, string[]> { ["reason"] = ["required"] };
                RejectedException.ThrowIfAny(errors);
            }

            if (count.Counted < balance.Reserved)
            {
                throw new RejectedException(RejectionKind.Conflict, "stock.below_reserved");
            }

            return (balance, ledger.Move(
                part, balance, StockMovementKind.Count, difference, new MovementNote(active.UserId, count.Reason)));
        }, cancellationToken);
    }

    internal static StockPlace PlaceOf(
        Dictionary<Guid, StockPlace> places, Guid binId, AccessScope scope, string field) =>
        places.TryGetValue(binId, out var place) && scope.Includes(place.FacilityId)
            ? place
            : throw FieldChecks.NotSupported(field);

    internal static void RequireOpen(StockPlace place)
    {
        if (!place.IsOpen)
        {
            throw new RejectedException(RejectionKind.Conflict, "warehouse.inactive");
        }
    }

    internal static void RequireActive(Part part)
    {
        if (!part.IsActive)
        {
            throw new RejectedException(RejectionKind.Conflict, "part.inactive");
        }
    }

    /// <summary>What is reserved lies in the bin and still belongs to work.</summary>
    internal static void RequireAvailable(StockBalance balance, decimal quantity)
    {
        if (balance.OnHand - balance.Reserved < quantity)
        {
            throw new RejectedException(RejectionKind.Conflict, "stock.not_enough");
        }
    }

    internal static void CheckReason(string? reason)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("reason", reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private Task<StockChange> WriteAsync(
        ActiveSession active, Permission permission, WriteKey? key, string location,
        Func<AccessScope, CancellationToken, Task<(StockBalance Balance, StockMovement? Movement)>> move,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = AccessRules.ScopeOf(grants, permission)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var (balance, movement) = await move(scope, token);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await queries.DescribeAsync(grants, active.UserId, balance, movement, token);
        }, cancellationToken);
}
