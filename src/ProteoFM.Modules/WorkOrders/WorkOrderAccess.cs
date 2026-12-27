using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// Turns the rule of <see cref="WorkOrderReader.Visible"/> round: who sees a piece of work now. It needs no signed-in
/// person, so the worker can use it too.
/// </summary>
public sealed class WorkOrderAccess(ProteoDbContext context)
{
    /// <summary>True while this person can open the work inside the organization. The portal has a rule of its own.</summary>
    public async Task<bool> CanSeeAsync(Guid userId, Guid workOrderId, CancellationToken cancellationToken)
    {
        var work = await context.WorkOrders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == workOrderId, cancellationToken);
        return work is not null
            && await PeopleWith(work).AnyAsync(member => member.UserId == userId, cancellationToken);
    }

    /// <summary>One page of these members by name. The search looks into the names.</summary>
    internal async Task<Page<PersonItem>> ListAsync(
        IQueryable<Membership> members, string? search, PageRequest page, string language,
        CancellationToken cancellationToken)
    {
        var rows = members.Join(
            context.MemberProfiles, member => member.UserId, profile => profile.UserId,
            (member, profile) => new { member.Id, profile.DisplayName });
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = SearchPattern.Containing(search);
            rows = rows.Where(row => EF.Functions.ILike(row.DisplayName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
        }

        var found = await rows.OrderByText(row => row.DisplayName, language).ThenBy(row => row.Id)
            .Skip(page.Offset).Take(page.Size)
            .Select(row => new PersonItem(row.Id, row.DisplayName, true)).ToListAsync(cancellationToken);
        return new Page<PersonItem>(found, await rows.CountAsync(cancellationToken));
    }

    /// <summary>The members who may decide a request of this kind in this facility.</summary>
    internal IQueryable<Membership> DecidersOf(Guid facilityId, WorkKind kind)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        return context.Memberships
            .Where(member => member.IsActive && planners.Any(grant => grant.MembershipId == member.Id
                && (grant.FacilityId == null || grant.FacilityId == facilityId)))
            .Doing(context, kind.TypeId).WhoMayHandle(context, kind.CategoryId, facilityId);
    }

    /// <summary>
    /// The open steps whose approver cannot decide the request any more, by the rule of <see cref="DecidersOf"/>. The
    /// database reads the facility, the type and the category from each request, so the rule is written out here.
    /// </summary>
    internal IQueryable<RequestApprovalStep> StepsWithoutDecider()
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        return context.RequestApprovalSteps.Where(step =>
            step.OpenedAt != null && step.DecidedAt == null && context.WorkOrders.Any(work => work.Id == step.WorkOrderId
                && !context.Memberships.Any(member => member.Id == step.ApproverId && member.IsActive
                    && planners.Any(grant => grant.MembershipId == member.Id
                        && (grant.FacilityId == null || grant.FacilityId == work.FacilityId))
                    && (!context.WorkTypeGrants.Any(limit => limit.MembershipId == member.Id)
                        || context.WorkTypeGrants.Any(
                            limit => limit.MembershipId == member.Id && limit.WorkTypeId == work.WorkTypeId))
                    && (!context.RequestCategories.Any(category => category.Id == work.CategoryId && category.IsSensitive)
                        || context.RequestCategoryTeams.Any(link =>
                            link.CategoryId == work.CategoryId && link.FacilityId == work.FacilityId
                            && context.TeamMembers.Any(row => row.TeamId == link.TeamId && row.MembershipId == member.Id))))));
    }

    /// <summary>The members who may decide a request of this kind in at least one facility.</summary>
    internal IQueryable<Membership> DecidersAnywhere(WorkKind kind)
    {
        var planners = context.HoldersOf(Permission.ManageWorkOrders);
        return context.Memberships.Doing(context, kind.TypeId)
            .Where(member => member.IsActive && planners.Any(grant => grant.MembershipId == member.Id
                && (!context.RequestCategories.Any(category => category.Id == kind.CategoryId && category.IsSensitive)
                    || context.RequestCategoryTeams.Any(link => link.CategoryId == kind.CategoryId
                        && (grant.FacilityId == null || grant.FacilityId == link.FacilityId)
                        && context.TeamMembers.Any(row => row.TeamId == link.TeamId && row.MembershipId == member.Id)))));
    }

    internal IQueryable<Membership> PeopleWith(WorkOrder work)
    {
        var isOpen = work.Status == WorkOrderStatus.Open;
        var planners = context.HoldersOf(Permission.ManageWorkOrders).Where(
            grant => grant.FacilityId == null || grant.FacilityId == work.FacilityId);
        var viewers = context.HoldersOf(Permission.ViewWorkOrders).Where(
            grant => grant.FacilityId == null || grant.FacilityId == work.FacilityId);

        // The policies of the worker also show due work of other organizations. Nobody here sees that.
        return context.Memberships.Doing(context, work.WorkTypeId).Where(member => member.IsActive && member.TenantId == work.TenantId
            && (planners.Any(grant => grant.MembershipId == member.Id)
                || (viewers.Any(grant => grant.MembershipId == member.Id)
                    && (member.Id == work.AssigneeId
                        || (isOpen
                            && (context.TeamMembers.Any(row =>
                                    row.TeamId == work.TeamId && row.MembershipId == member.Id)
                                || context.DepartmentMembers.Any(row =>
                                    row.DepartmentId == work.DepartmentId && row.MembershipId == member.Id)))))))
            .WhoMayHandle(context, work.CategoryId, work.FacilityId);
    }
}
