using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>Records that the deployment operator has checked who owns a domain.</summary>
public sealed class DomainVerifier(
    ProteoDbContext context, ITenantSession session, EventRecorder events, TimeProvider clock)
{
    /// <returns>The number of routes of this domain that now work.</returns>
    public Task<int> VerifyAsync(Guid tenantId, string domain, CancellationToken cancellationToken)
    {
        var name = EmailDomain.Normalize(domain);
        return session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            var routes = await context.AuthProviderDomains.Where(row => row.Domain == name).ToListAsync(token);
            foreach (var route in routes)
            {
                route.VerifiedAt ??= clock.GetUtcNow();
                events.Audit(
                    "provider.domain_verified", "auth_provider", route.ProviderId, actorUserId: null,
                    new { route.Domain });
            }

            await context.SaveChangesAsync(token);
            return routes.Count;
        }, cancellationToken);
    }
}
