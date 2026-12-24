using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Runs work for a signed-in person after checking a permission in the same transaction.</summary>
public sealed class OrganizationAccess(ProteoDbContext context, ITenantSession session)
{
    public Task<T> ExecuteAsync<T>(
        ActiveSession active, Permission permission, Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(work);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            var grants = await context.RoleAssignments
                .Where(row => context.Memberships.Any(member =>
                    member.Id == row.MembershipId && member.UserId == active.UserId && member.IsActive))
                .Select(row => new Grant(row.Role, row.FacilityId)).ToListAsync(token);
            return AccessRules.IsAllowed(grants, permission, facilityId: null)
                ? await work(token)
                : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }, cancellationToken);
    }
}
