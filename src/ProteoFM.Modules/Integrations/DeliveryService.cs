using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <param name="Id">The message. The receiver finds the same number in it.</param>
/// <param name="ConnectorId">The connection.</param>
/// <param name="SourceSystem">The outside system.</param>
/// <param name="EventType">What it tells about.</param>
/// <param name="State">Whether it was sent.</param>
/// <param name="Attempts">How often it was tried.</param>
/// <param name="NextTryAt">When the worker tries again. Empty for a failed message that waits for a person.</param>
/// <param name="Error">The kind of the last error.</param>
/// <param name="AnswerStatus">The status of the last answer.</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="SentAt">When the receiver took it.</param>
/// <param name="Version">Has to come back with a replay.</param>
public sealed record DeliveryItem(
    Guid Id, Guid ConnectorId, string SourceSystem, WebhookEvent EventType, DeliveryState State, int Attempts,
    DateTimeOffset? NextTryAt, string? Error, int? AnswerStatus, DateTimeOffset CreatedAt, DateTimeOffset? SentAt,
    int Version);

/// <param name="Item">The message.</param>
/// <param name="Payload">What was sent.</param>
/// <param name="Answer">The first 500 signs of the last answer.</param>
public sealed record DeliveryDetails(DeliveryItem Item, JsonElement Payload, string? Answer);

/// <param name="ConnectorId">A connection with an address.</param>
public sealed record IntegrationTest(Guid ConnectorId);

/// <summary>Shows the administrator what went out, sends a test and repeats what failed.</summary>
public sealed class DeliveryService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, WebhookWriter queue,
    EventRecorder events, TimeProvider clock)
{
    public Task<Page<DeliveryItem>> ListAsync(
        ActiveSession active, DeliveryState? state, Guid? connectorId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            var rows = context.Deliveries.AsNoTracking()
                .Where(row => (state == null || row.State == state) && (connectorId == null || row.ConnectorId == connectorId));
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<DeliveryItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<DeliveryDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            // Without the lock: the worker holds it while the receiver answers.
            var row = await context.Deliveries.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token)
                ?? throw NotFound();
            return new DeliveryDetails(
                (await DescribeAsync([row], token))[0], JsonSerializer.Deserialize<JsonElement>(row.Payload), row.Answer);
        }, cancellationToken);

    /// <summary>Writes a test message for the connection. It takes the same way as every other one.</summary>
    public Task<DeliveryItem> TestAsync(
        ActiveSession active, IntegrationTest input, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            var connector = await context.FindConnectorAsync(input.ConnectorId, token);
            RequireReceiver(connector);
            var delivery = queue.Add(connector, WebhookEvent.Test, null);
            events.Audit("connector.tested", Connector.Subject, connector.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{delivery.Id}");
            await context.SaveChangesAsync(token);
            return (await DescribeAsync([delivery], token))[0];
        }, cancellationToken);
    }

    public Task<DeliveryItem> ReplayAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageIntegrations, token);

            // Looked at before the lock too: a message that is on its way would hold up the whole organization here.
            RequireFailed(await context.Deliveries.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token), version);
            var row = RequireFailed(await LockAsync(id, token), version);
            RequireReceiver(await context.FindConnectorAsync(row.ConnectorId, token));
            WebhookWriter.Repeat(events, row);
            events.Audit("delivery.replayed", Delivery.Subject, id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return (await DescribeAsync([row], token))[0];
        }, cancellationToken);

    /// <summary>Nothing goes to a connection that has ended or that names no address.</summary>
    private void RequireReceiver(Connector connector)
    {
        connector.RequireOpen(clock.GetUtcNow());
        if (connector.WebhookAddress is null)
        {
            throw new RejectedException(RejectionKind.Conflict, "integration.no_address");
        }
    }

    /// <summary>The lock keeps the sweep and a person from repeating the same message.</summary>
    private Task<Delivery?> LockAsync(Guid id, CancellationToken cancellationToken) =>
        context.Deliveries.FromSql($"SELECT * FROM org.deliveries WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    private static Delivery RequireFailed(Delivery? row, int version)
    {
        if (row is null)
        {
            throw NotFound();
        }

        if (row.Version != version)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }

        return row.State == DeliveryState.Failed
            ? row
            : throw new RejectedException(RejectionKind.Conflict, "integration.not_failed");
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private async Task<List<DeliveryItem>> DescribeAsync(List<Delivery> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.ConnectorId).Distinct().ToList();
        var names = await context.Connectors.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.SourceSystem, cancellationToken);
        return [.. rows.Select(row => new DeliveryItem(
            row.Id, row.ConnectorId, names[row.ConnectorId], row.EventType, row.State, row.Attempts, row.NextTryAt,
            row.LastError, row.AnswerStatus, row.CreatedAt, row.SentAt, row.Version))];
    }
}
