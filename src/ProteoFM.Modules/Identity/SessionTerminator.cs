using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Ends every session of an organization, for example after a restore or an incident.</summary>
public sealed class SessionTerminator(ProteoDbContext context, ITenantSession session, TimeProvider clock)
{
    /// <returns>The number of ended sessions.</returns>
    public Task<int> EndAllAsync(Guid tenantId, CancellationToken cancellationToken) =>
        session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            var ended = await context.Sessions.ExecuteDeleteAsync(token);
            context.Add(new AuditEvent
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                Action = "sessions.ended",
                SubjectType = "tenant",
                SubjectId = tenantId,
                OccurredAt = clock.GetUtcNow(),
            });
            await context.SaveChangesAsync(token);
            return ended;
        }, cancellationToken);
}
