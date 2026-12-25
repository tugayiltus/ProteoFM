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
    internal async Task RequireAsync(Assignment assignment, Guid facilityId, CancellationToken cancellationToken)
    {
        if (assignment.AssigneeId is { } assigneeId && !await context.Memberships.AnyAsync(
            member => member.Id == assigneeId && member.IsActive && context.RoleAssignments.Any(grant =>
                grant.MembershipId == member.Id && grant.Role == Role.Technician
                && (grant.FacilityId == null || grant.FacilityId == facilityId)),
            cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("assigneeId");
        }

        if (assignment.TeamId is { } teamId && !await context.Teams.AnyAsync(
            team => team.Id == teamId && team.FacilityId == facilityId && team.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("teamId");
        }

        if (assignment.DepartmentId is { } departmentId && (assignment.TeamId is not null
            || !await context.Departments.AnyAsync(
                department => department.Id == departmentId && department.IsActive, cancellationToken)))
        {
            throw WorkOrderRefusals.WrongTarget("departmentId");
        }
    }
}
