using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// Turns the rule of <see cref="WorkOrderReader.Visible"/> round: who sees a piece of work now. It needs no signed-in
/// person, so the worker can use it too.
/// </summary>
public sealed class WorkOrderAccess(ProteoDbContext context)
{
    private static readonly List<Role> Planners = AccessRules.RolesWith(Permission.ManageWorkOrders);
    private static readonly List<Role> Viewers = AccessRules.RolesWith(Permission.ViewWorkOrders);

    /// <summary>True while this person can open the work inside the organization. The portal has a rule of its own.</summary>
    public async Task<bool> CanSeeAsync(Guid userId, Guid workOrderId, CancellationToken cancellationToken)
    {
        var work = await context.WorkOrders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == workOrderId, cancellationToken);
        return work is not null
            && await PeopleWith(work).AnyAsync(member => member.UserId == userId, cancellationToken);
    }

    internal IQueryable<Membership> PeopleWith(WorkOrder work)
    {
        var isOpen = work.Status == WorkOrderStatus.Open;
        var grants = context.RoleAssignments.Where(
            grant => grant.FacilityId == null || grant.FacilityId == work.FacilityId);

        // The policies of the worker also show due work of other organizations. Nobody here sees that.
        return context.Memberships.Where(member => member.IsActive && member.TenantId == work.TenantId
            && (grants.Any(grant => grant.MembershipId == member.Id && Planners.Contains(grant.Role))
                || (grants.Any(grant => grant.MembershipId == member.Id && Viewers.Contains(grant.Role))
                    && (member.Id == work.AssigneeId
                        || (isOpen
                            && (context.TeamMembers.Any(row =>
                                    row.TeamId == work.TeamId && row.MembershipId == member.Id)
                                || context.DepartmentMembers.Any(row =>
                                    row.DepartmentId == work.DepartmentId && row.MembershipId == member.Id)))))));
    }
}
