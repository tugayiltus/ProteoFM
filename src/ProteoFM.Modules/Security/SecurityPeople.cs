using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Security;

/// <summary>The members of a facility who can take over a shift or receive a visitor.</summary>
public sealed class SecurityPeople(ProteoDbContext context, OrganizationAccess access)
{
    private static readonly List<Role> Handlers = AccessRules.RolesWith(Permission.HandleIncidents);

    public Task<IReadOnlyList<SecurityPerson>> ListAsync(
        ActiveSession active, Guid facilityId, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync<IReadOnlyList<SecurityPerson>>(active, async (grants, token) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.HandleIncidents, facilityId)
                && !AccessRules.IsAllowed(grants, Permission.ManageVisitors, facilityId))
            {
                throw SecurityRefusals.Forbidden();
            }

            var handlers = HandlersOf(facilityId);
            return await Present(facilityId)
                .Join(
                    context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                    (_, profile) => new { profile.UserId, profile.DisplayName })
                .OrderBy(row => row.DisplayName).ThenBy(row => row.UserId)
                .Select(row => new SecurityPerson(row.UserId, row.DisplayName, handlers.Any(id => id == row.UserId)))
                .ToListAsync(token);
        }, cancellationToken);

    internal Task<bool> HandlesIncidentsAsync(Guid userId, Guid facilityId, CancellationToken cancellationToken) =>
        HandlersOf(facilityId).AnyAsync(id => id == userId, cancellationToken);

    internal Task<bool> IsPresentAsync(Guid userId, Guid facilityId, CancellationToken cancellationToken) =>
        Present(facilityId).AnyAsync(member => member.UserId == userId, cancellationToken);

    private IQueryable<Membership> Present(Guid facilityId) =>
        context.Memberships.Where(member => member.IsActive && context.RoleAssignments.Any(
            grant => grant.MembershipId == member.Id && (grant.FacilityId == null || grant.FacilityId == facilityId)));

    private IQueryable<Guid> HandlersOf(Guid facilityId) =>
        context.Memberships.Where(member => member.IsActive && context.RoleAssignments.Any(
                grant => grant.MembershipId == member.Id && Handlers.Contains(grant.Role)
                    && (grant.FacilityId == null || grant.FacilityId == facilityId)))
            .Select(member => member.UserId);
}
