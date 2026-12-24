using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Ends every session of an organization, for example after a restore or an incident.</summary>
public sealed class SessionTerminator(ProteoDbContext context, ITenantSession session, EventRecorder events)
{
    /// <returns>The number of ended sessions.</returns>
    public Task<int> EndAllAsync(Guid tenantId, CancellationToken cancellationToken) =>
        session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            var ended = await context.Sessions.ExecuteDeleteAsync(token);
            events.Audit("sessions.ended", "tenant", tenantId, actorUserId: null);
            await context.SaveChangesAsync(token);
            return ended;
        }, cancellationToken);
}
