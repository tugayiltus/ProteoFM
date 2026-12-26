using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Who does the work: a person, a queue, both or nobody yet.</summary>
/// <param name="AssigneeId">The membership of the person.</param>
/// <param name="TeamId">The team whose queue holds the work. Not together with a department.</param>
/// <param name="DepartmentId">The department whose queue holds the work.</param>
public sealed record Assignment(Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId);

/// <summary>Checks that the chosen person or queue can do work in a facility.</summary>
public sealed class AssignmentRules(ProteoDbContext context)
{
    internal static bool IsTechnician(IReadOnlyCollection<Grant> grants, Guid facilityId) =>
        grants.Any(grant => grant.Role == Role.Technician && (grant.FacilityId is null || grant.FacilityId == facilityId));

    /// <summary>The members who can be given work of a type in a facility. Null stands for something without a type.</summary>
    internal IQueryable<Membership> TechniciansOf(Guid facilityId, Guid? workTypeId) => context.Memberships
        .Where(member => member.IsActive && context.RoleAssignments.Any(grant =>
            grant.MembershipId == member.Id && grant.Role == Role.Technician
            && (grant.FacilityId == null || grant.FacilityId == facilityId)))
        .Doing(context, workTypeId);

    internal async Task RequireAsync(
        Assignment assignment, Guid facilityId, Guid? workTypeId, CancellationToken cancellationToken)
    {
        if (await FindRefusedAsync(assignment, facilityId, workTypeId, cancellationToken) is { } field)
        {
            throw WorkOrderRefusals.WrongTarget(field);
        }
    }

    /// <summary>
    /// Work does not change to a type that its assigned person may not see. That person would lose the work with the timer
    /// still running, so a planner first gives it to somebody else.
    /// </summary>
    internal async Task RequireTypeAsync(Guid? assigneeId, Guid workTypeId, CancellationToken cancellationToken)
    {
        if (assigneeId is not null && !await context.Memberships.Doing(context, workTypeId)
            .AnyAsync(member => member.Id == assigneeId, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("assigneeId");
        }
    }

    internal async Task<bool> AllowsAsync(
        Assignment assignment, Guid facilityId, Guid? workTypeId, CancellationToken cancellationToken) =>
        await FindRefusedAsync(assignment, facilityId, workTypeId, cancellationToken) is null;

    /// <returns>The field that names somebody who cannot have the work, or null.</returns>
    private async Task<string?> FindRefusedAsync(
        Assignment assignment, Guid facilityId, Guid? workTypeId, CancellationToken cancellationToken)
    {
        if (assignment.AssigneeId is { } assigneeId && !await TechniciansOf(facilityId, workTypeId)
            .AnyAsync(member => member.Id == assigneeId, cancellationToken))
        {
            return "assigneeId";
        }

        if (assignment.TeamId is { } teamId && !await context.Teams.AnyAsync(
            team => team.Id == teamId && team.FacilityId == facilityId && team.IsActive, cancellationToken))
        {
            return "teamId";
        }

        return assignment.DepartmentId is { } departmentId && (assignment.TeamId is not null
            || !await context.Departments.AnyAsync(
                department => department.Id == departmentId && department.IsActive, cancellationToken))
            ? "departmentId"
            : null;
    }
}
