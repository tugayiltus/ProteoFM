using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Trials;

/// <summary>Records that the operator lets an organization go on after its trial.</summary>
public sealed class TrialContinuation(
    ProteoDbContext context, ITenantSession session, EventRecorder events, TimeProvider clock)
{
    /// <returns>False when the organization never started a trial.</returns>
    public Task<bool> ContinueAsync(Guid tenantId, CancellationToken cancellationToken) =>
        session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            if (await context.TrialPeriods.SingleOrDefaultAsync(token) is not { } period)
            {
                return false;
            }

            if (period.ContinuedAt is null)
            {
                period.ContinuedAt = clock.GetUtcNow();
                events.Audit("trial.continued", TrialService.AuditSubject, period.Id, actorUserId: null);
                await context.SaveChangesAsync(token);
            }

            return true;
        }, cancellationToken);
}
