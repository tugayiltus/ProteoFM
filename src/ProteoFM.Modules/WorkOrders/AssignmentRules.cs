using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Who does the work: a person, a queue, both or nobody yet.</summary>
/// <param name="AssigneeId">The membership of the person.</param>
/// <param name="TeamId">The team whose queue holds the work. Not together with a department.</param>
/// <param name="DepartmentId">The department whose queue holds the work.</param>
public sealed record Assignment(Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId)
{
    internal bool IsEmpty => AssigneeId is null && TeamId is null && DepartmentId is null;
}

/// <summary>Checks that the chosen person or queue can do work in a facility.</summary>
public sealed class AssignmentRules(ProteoDbContext context)
{
    internal static bool IsTechnician(IReadOnlyCollection<Grant> grants, Guid facilityId) =>
        grants.Any(grant => grant.Role == Role.Technician && (grant.FacilityId is null || grant.FacilityId == facilityId));

    /// <summary>The members who can be given work in a facility.</summary>
    internal IQueryable<Membership> TechniciansOf(Guid facilityId) => context.Memberships
        .Where(member => member.IsActive && context.RoleAssignments.Any(grant =>
            grant.MembershipId == member.Id && grant.Role == Role.Technician
            && (grant.FacilityId == null || grant.FacilityId == facilityId)));

    /// <summary>The members who can do this work. In a sensitive category these are only the ones of its teams.</summary>
    internal IQueryable<Membership> TechniciansFor(IAssignableWork work) =>
        TechniciansOf(work.FacilityId).WhoMayHandle(context, work.CategoryId, work.FacilityId);

    internal async Task RequireAsync(
        Assignment assignment, Guid facilityId, Guid? categoryId, CancellationToken cancellationToken)
    {
        var isSensitive = await context.IsSensitiveAsync(categoryId, cancellationToken);
        if (assignment.AssigneeId is { } assigneeId && !await TechniciansOf(facilityId)
            .WhoMayHandle(context, categoryId, facilityId)
            .AnyAsync(member => member.Id == assigneeId, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("assigneeId");
        }

        if (assignment.TeamId is { } teamId && !await context.Teams.AnyAsync(
            team => team.Id == teamId && team.FacilityId == facilityId && team.IsActive
                && (!isSensitive || context.RequestCategoryTeams.Any(
                    link => link.CategoryId == categoryId && link.TeamId == teamId)), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("teamId");
        }

        if (assignment.DepartmentId is { } departmentId && (assignment.TeamId is not null || isSensitive
            || !await context.Departments.AnyAsync(
                department => department.Id == departmentId && department.IsActive, cancellationToken)))
        {
            throw WorkOrderRefusals.WrongTarget("departmentId");
        }
    }
}
