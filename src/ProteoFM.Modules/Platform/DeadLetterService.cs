using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Platform;

/// <summary>Shows events that ran out of attempts and sends them again after the cause is fixed.</summary>
public sealed class DeadLetterService(
    ProteoDbContext context, ITenantSession session, EventRecorder events, TimeProvider clock)
{
    /// <summary>The reason of an event that an operator set aside instead of sending it.</summary>
    public const string SetAsideReason = "SetAside";

    public Task<List<OutboxMessage>> ListAsync(Guid tenantId, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            new TenantScope(tenantId, null),
            token => context.Outbox.AsNoTracking().Where(row => row.DeadLetteredAt != null)
                .OrderBy(row => row.DeadLetteredAt).ThenBy(row => row.Id).ToListAsync(token),
            cancellationToken);

    /// <returns>The number of events that will be delivered again.</returns>
    public Task<int> RetryAllAsync(Guid tenantId, CancellationToken cancellationToken) =>
        session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            var count = await context.Outbox.Where(row => row.DeadLetteredAt != null).ExecuteUpdateAsync(
                row => row.SetProperty(item => item.DeadLetteredAt, (DateTimeOffset?)null)
                    .SetProperty(item => item.Attempts, 0)
                    .SetProperty(item => item.AvailableAt, clock.GetUtcNow()),
                token);
            if (count > 0)
            {
                events.Audit("outbox.retried", "tenant", tenantId, actorUserId: null, new { count });
                await context.SaveChangesAsync(token);
            }

            return count;
        }, cancellationToken);

    /// <summary>
    /// Moves waiting events to the dead letters. After a restore nobody knows which of them the original installation
    /// has sent since the backup. They stay listed, and a retry still sends them.
    /// </summary>
    /// <returns>The number of events that were set aside.</returns>
    public Task<int> SetAsideAsync(
        Guid tenantId, IReadOnlyCollection<string> types, CancellationToken cancellationToken) =>
        session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            var count = await context.Outbox
                .Where(row => row.ProcessedAt == null && row.DeadLetteredAt == null && types.Contains(row.Type))
                .ExecuteUpdateAsync(
                    row => row.SetProperty(item => item.DeadLetteredAt, clock.GetUtcNow())
                        .SetProperty(item => item.LastError, SetAsideReason),
                    token);
            if (count > 0)
            {
                events.Audit("outbox.set_aside", "tenant", tenantId, actorUserId: null, new { count });
                await context.SaveChangesAsync(token);
            }

            return count;
        }, cancellationToken);
}
