using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.PersonalData;

/// <summary>
/// Two ways out that the person takes alone. Leaving ends the membership in one organization. Closing ends the
/// account and with it every membership. Neither of them deletes data.
/// </summary>
public sealed class AccountExit(
    ProteoDbContext context, ITenantSession session, IdentityProof proof, MembershipEnd end,
    PersonalDataClearing clearing, SessionService sessions, EventRecorder events, TimeProvider clock)
{
    private const string LeftAction = "member.left";

    /// <summary>Leaves the organization of the session. A repeat finds nothing left to do.</summary>
    public async Task LeaveAsync(
        ActiveSession active, Credentials? credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        await proof.RequireAsync(active, credentials, cancellationToken);
        await session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            await LeaveCurrentAsync(active.TenantId, active.UserId, token);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Leaves every organization and makes the account unusable, all or nothing. Name and address stay until the
    /// organizations have decided about them.
    /// </summary>
    public async Task CloseAsync(
        ActiveSession active, Credentials? credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        await proof.RequireAsync(active, credentials, cancellationToken);
        await session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            // Always in the same order, so that two of these cannot wait for each other.
            var memberships = await context.Memberships.IgnoreQueryFilters().AsNoTracking()
                .Where(row => row.UserId == active.UserId).OrderBy(row => row.TenantId)
                .Select(row => new { row.TenantId, row.IsActive }).ToListAsync(token);
            if (active.ProviderId is not null
                && memberships.Any(row => row.IsActive && row.TenantId != active.TenantId))
            {
                // One organization's identity provider does not vouch for a person in another organization.
                throw new RejectedException(RejectionKind.Forbidden, "auth.reauthentication_required");
            }

            foreach (var membership in memberships)
            {
                await session.MoveToAsync(membership.TenantId, token);
                await LeaveCurrentAsync(membership.TenantId, active.UserId, token);
                await context.ExternalIdentities.Where(row => row.UserId == active.UserId).ExecuteDeleteAsync(token);
            }

            await session.MoveToAsync(active.TenantId, token);
            await CloseAccountAsync(active.UserId, token);
            return true;
        }, cancellationToken);
    }

    private async Task LeaveCurrentAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        await context.LockTenantAsync(tenantId, cancellationToken);
        var member = await context.Memberships.SingleAsync(row => row.UserId == userId, cancellationToken);
        if (member.IsActive)
        {
            await end.EndAsync(member, LeftAction, userId, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task CloseAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await context.LockUserAsync(userId, cancellationToken);
        if (user.ClosedAt is not null)
        {
            return;
        }

        // Without a user name and a password hash there is nothing left to sign in with.
        user.UserName = null;
        user.NormalizedUserName = null;
        user.PasswordHash = null;
        user.TwoFactorEnabled = false;
        user.SecurityStamp = Guid.NewGuid().ToString();
        user.ClosedAt = clock.GetUtcNow();
        user.Version++;
        await context.Set<IdentityUserToken<Guid>>().Where(row => row.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await sessions.EndAllOfAsync(userId, exceptSessionId: null, cancellationToken);
        events.Audit("account.closed", "user", userId, userId);
        await context.SaveChangesAsync(cancellationToken);
        await clearing.ClearClosedAccountAsync(userId, cancellationToken);
    }
}
