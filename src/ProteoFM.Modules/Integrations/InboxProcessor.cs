using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// Keeps an entry and applies it in one transaction. What does not fit takes nothing with it: its changes are rolled back and
/// the entry waits in the queue of errors. The caller holds the lock of the organization.
/// </summary>
public sealed class InboxProcessor(
    ProteoDbContext context, OrderInbox orders, PartInbox parts, PeopleInbox people, EventRecorder events,
    TimeProvider clock)
{
    private const string Savepoint = "inbox";

    internal async Task<(InboxEvent Entry, bool IsRepeated)> ReceiveAsync(
        Connector connector, NewInboxEvent input, int mostFailed, TimeSpan wait, CancellationToken cancellationToken)
    {
        var payload = input.Write();
        var hash = NewInboxEvent.HashOf(payload);
        var known = context.InboxEvents.Where(row => row.SourceSystem == connector.SourceSystem);
        var sameRecord = known.Where(row => row.Kind == input.Kind && row.ExternalKey == input.Key);
        if (await sameRecord.AsNoTracking().SingleOrDefaultAsync(
            row => row.ExternalVersion == input.Version, cancellationToken) is { } earlier)
        {
            return earlier.ContentHash.AsSpan().SequenceEqual(hash)
                ? (earlier, true)
                : throw new RejectedException(RejectionKind.Mismatch, "idempotency.mismatch");
        }

        if (await known.CountAsync(row => row.State == InboxState.Failed, cancellationToken) >= mostFailed)
        {
            throw new RejectedException(RejectionKind.Unavailable, "integration.busy") { RetryAfter = wait };
        }

        var isLate = await sameRecord.AnyAsync(row => row.ExternalVersion > input.Version, cancellationToken);
        var entry = new InboxEvent
        {
            Id = Guid.CreateVersion7(),
            TenantId = connector.TenantId,
            ConnectorId = connector.Id,
            SourceSystem = connector.SourceSystem,
            Kind = input.Kind,
            ExternalKey = input.Key,
            ExternalVersion = input.Version,
            FacilityId = input.FacilityId,
            Payload = payload,
            ContentHash = hash,
            State = isLate ? InboxState.OutOfOrder : InboxState.Failed,
            ReceivedAt = clock.GetUtcNow(),
        };
        context.Add(entry);
        await context.SaveChangesAsync(cancellationToken);
        return (isLate ? entry : await ApplyAsync(entry, connector, null, cancellationToken), false);
    }

    /// <summary>Tries a stored entry and writes down how it ended.</summary>
    /// <param name="stored">The entry. It is already in the database.</param>
    /// <param name="connector">The connection whose sites count. New records name the person who made it.</param>
    /// <param name="actor">The person who repeats the entry, or empty when it just came.</param>
    /// <param name="cancellationToken">Ends the transaction.</param>
    internal async Task<InboxEvent> ApplyAsync(
        InboxEvent stored, Connector connector, Guid? actor, CancellationToken cancellationToken)
    {
        var (id, connectorId) = (stored.Id, connector.Id);
        var transaction = context.Database.CurrentTransaction!;
        await transaction.CreateSavepointAsync(Savepoint, cancellationToken);
        try
        {
            await ApplyContentAsync(stored, connector, cancellationToken);
            Finish(stored, InboxState.Applied, null);
            events.Audit("inbox_event.applied", InboxEvent.Subject, id, actor, new { connectorId, stored.PurchaseOrderId });
            await context.SaveChangesAsync(cancellationToken);
            await transaction.ReleaseSavepointAsync(Savepoint, cancellationToken);
            return stored;
        }
        catch (RejectedException refused)
        {
            await transaction.RollbackToSavepointAsync(Savepoint, cancellationToken);
            context.ChangeTracker.Clear();
            var entry = await context.InboxEvents.SingleAsync(row => row.Id == id, cancellationToken);
            Finish(entry, InboxState.Failed, refused);
            await context.SaveChangesAsync(cancellationToken);
            return entry;
        }
    }

    private Task ApplyContentAsync(InboxEvent entry, Connector connector, CancellationToken cancellationToken)
    {
        var content = NewInboxEvent.Read(entry.Payload);
        return entry.Kind switch
        {
            InboxKind.Order => orders.ApplyAsync(entry, connector.CreatedBy, content.Order!, cancellationToken),
            InboxKind.Catalog => parts.ApplyCatalogAsync(entry, connector, content.Catalog!, cancellationToken),
            InboxKind.Stock => parts.ApplyStockAsync(entry, content.Stock!, cancellationToken),
            InboxKind.Availability => people.ApplyPeriodAsync(entry, content.Availability!, cancellationToken),
            InboxKind.Certificate => people.ApplyProofAsync(entry, content.Certificate!, cancellationToken),
            _ => throw new InvalidOperationException($"No rules for entries of the kind {entry.Kind}."),
        };
    }

    private void Finish(InboxEvent entry, InboxState state, RejectedException? refused)
    {
        entry.State = state;
        entry.Attempts++;
        entry.AppliedAt = state == InboxState.Applied ? clock.GetUtcNow() : null;
        entry.LastError = refused?.Code;
        entry.ErrorFields = [.. (refused?.Errors ?? new Dictionary<string, string[]>())
            .Select(field => $"{field.Key}: {string.Join(", ", field.Value)}")];
        entry.Version++;
    }
}
