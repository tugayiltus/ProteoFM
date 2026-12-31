using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <param name="Id">The entry.</param>
/// <param name="ConnectorId">The connection that brought it.</param>
/// <param name="SourceSystem">The outside system.</param>
/// <param name="Kind">What it is about.</param>
/// <param name="Key">The key of the record in the outside system.</param>
/// <param name="ExternalVersion">The version of the record in the outside system.</param>
/// <param name="FacilityId">The site.</param>
/// <param name="FacilityName">The name of the site.</param>
/// <param name="State">What became of it.</param>
/// <param name="Attempts">How often it was tried.</param>
/// <param name="Error">The code of the last error.</param>
/// <param name="ErrorFields">The fields that did not fit.</param>
/// <param name="ReceivedAt">When it came.</param>
/// <param name="AppliedAt">When it had its effect.</param>
/// <param name="PurchaseOrderId">The order that it made or changed.</param>
/// <param name="Version">Has to come back with every step.</param>
public sealed record InboxItem(
    Guid Id, Guid ConnectorId, string SourceSystem, InboxKind Kind, string Key, long ExternalVersion, Guid FacilityId,
    string FacilityName, InboxState State, int Attempts, string? Error, IReadOnlyList<string> ErrorFields,
    DateTimeOffset ReceivedAt, DateTimeOffset? AppliedAt, Guid? PurchaseOrderId, int Version);

/// <param name="Item">The entry.</param>
/// <param name="Content">What the outside system sent.</param>
public sealed record InboxDetails(InboxItem Item, NewInboxEvent Content);

/// <summary>Shows the administrator what came in, repeats what failed and puts away what is not needed.</summary>
public sealed class InboxAdministration(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, InboxProcessor processor,
    EventRecorder events, TimeProvider clock)
{
    public Task<Page<InboxItem>> ListAsync(
        ActiveSession active, InboxState? state, Guid? connectorId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            var rows = context.InboxEvents.AsNoTracking()
                .Where(row => (state == null || row.State == state) && (connectorId == null || row.ConnectorId == connectorId));
            var found = await rows.OrderByDescending(row => row.ReceivedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<InboxItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<InboxDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            var entry = await FindAsync(id, token);
            return new InboxDetails((await DescribeAsync([entry], token))[0], NewInboxEvent.Read(entry.Payload));
        }, cancellationToken);

    /// <summary>Tries a failed entry again. When a newer version was applied since, the entry is too late.</summary>
    public Task<InboxItem> ReplayAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken) =>
        StepAsync(active, id, version, key, location, async (entry, token) =>
        {
            if (await context.InboxEvents.AnyAsync(
                row => row.SourceSystem == entry.SourceSystem && row.Kind == entry.Kind
                    && row.ExternalKey == entry.ExternalKey && row.ExternalVersion > entry.ExternalVersion
                    && row.State == InboxState.Applied, token))
            {
                entry.State = InboxState.OutOfOrder;
                entry.Version++;
                return entry;
            }

            return await processor.ApplyAsync(entry, await ConnectorForAsync(entry, token), active.UserId, token);
        }, cancellationToken);

    public Task<InboxItem> DismissAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken) =>
        StepAsync(active, id, version, key, location, (entry, _) =>
        {
            entry.State = InboxState.Dismissed;
            entry.Version++;
            events.Audit("inbox_event.dismissed", InboxEvent.Subject, id, active.UserId);
            return Task.FromResult(entry);
        }, cancellationToken);

    private Task<InboxItem> StepAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<InboxEvent, CancellationToken, Task<InboxEvent>> step, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            var entry = await FindAsync(id, token);
            if (entry.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (entry.State != InboxState.Failed)
            {
                throw new RejectedException(RejectionKind.Conflict, "integration.not_failed");
            }

            var after = await step(entry, token);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return (await DescribeAsync([after], token))[0];
        }, cancellationToken);

    /// <summary>
    /// The sites of a connection never change, so a person replaces one that is too narrow. The open connection of the same
    /// system counts when it could send the entry itself, and otherwise the one that brought it.
    /// </summary>
    private async Task<Connector> ConnectorForAsync(InboxEvent entry, CancellationToken cancellationToken)
    {
        var ofSystem = await context.Connectors.AsNoTracking().Where(row => row.SourceSystem == entry.SourceSystem)
            .ToListAsync(cancellationToken);
        var scope = NewInboxEvent.ScopeOf(entry.Kind);
        return ofSystem.Find(row =>
                row.IsOpenAt(clock.GetUtcNow()) && row.Has(scope) && row.FacilityIds.Contains(entry.FacilityId))
            ?? ofSystem.Single(row => row.Id == entry.ConnectorId);
    }

    private async Task<InboxEvent> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.InboxEvents.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private async Task<List<InboxItem>> DescribeAsync(List<InboxEvent> rows, CancellationToken cancellationToken)
    {
        var sites = rows.Select(row => row.FacilityId).Distinct().ToList();
        var names = await context.Facilities.Where(row => sites.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return [.. rows.Select(row => new InboxItem(
            row.Id, row.ConnectorId, row.SourceSystem, row.Kind, row.ExternalKey, row.ExternalVersion, row.FacilityId,
            names[row.FacilityId], row.State, row.Attempts, row.LastError, row.ErrorFields, row.ReceivedAt, row.AppliedAt,
            row.PurchaseOrderId, row.Version))];
    }
}
