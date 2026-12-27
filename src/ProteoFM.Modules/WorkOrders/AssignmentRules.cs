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

/// <summary>What limits by work type and sensitive categories look at. The default stands for something without both.</summary>
internal readonly record struct WorkKind(Guid? TypeId, Guid? CategoryId)
{
    public static WorkKind Of(IAssignableWork work) => new(work.WorkTypeId, work.CategoryId);
}

/// <summary>Checks that the chosen person or queue can do work in a facility.</summary>
public sealed class AssignmentRules(ProteoDbContext context)
{
    internal static bool IsTechnician(IReadOnlyCollection<AccessGrant> grants, Guid facilityId) =>
        grants.OfType<Grant>().Any(
            grant => grant.Role == Role.Technician && (grant.FacilityId is null || grant.FacilityId == facilityId));

    /// <summary>The members who can be given work of a kind in a facility.</summary>
    internal IQueryable<Membership> TechniciansOf(Guid facilityId, WorkKind kind) => context.Memberships
        .Where(member => member.IsActive && context.RoleAssignments.Any(grant =>
            grant.MembershipId == member.Id && grant.Role == Role.Technician
            && (grant.FacilityId == null || grant.FacilityId == facilityId)))
        .Doing(context, kind.TypeId).WhoMayHandle(context, kind.CategoryId, facilityId);

    /// <summary>The members who can do this work.</summary>
    internal IQueryable<Membership> TechniciansFor(IAssignableWork work) => TechniciansOf(work.FacilityId, WorkKind.Of(work));

    internal async Task RequireAsync(
        Assignment assignment, Guid facilityId, WorkKind kind, CancellationToken cancellationToken)
    {
        if (await FindRefusedAsync(assignment, facilityId, kind, cancellationToken) is { } field)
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
        Assignment assignment, Guid facilityId, WorkKind kind, CancellationToken cancellationToken) =>
        await FindRefusedAsync(assignment, facilityId, kind, cancellationToken) is null;

    /// <summary>In a sensitive category only its teams and their people get the work, and never a department.</summary>
    /// <returns>The field that names somebody who cannot have the work, or null.</returns>
    private async Task<string?> FindRefusedAsync(
        Assignment assignment, Guid facilityId, WorkKind kind, CancellationToken cancellationToken)
    {
        if (assignment.AssigneeId is { } assigneeId && !await TechniciansOf(facilityId, kind)
            .AnyAsync(member => member.Id == assigneeId, cancellationToken))
        {
            return "assigneeId";
        }

        var isSensitive = await context.IsSensitiveAsync(kind.CategoryId, cancellationToken);
        if (assignment.TeamId is { } teamId && !await context.Teams.AnyAsync(
            team => team.Id == teamId && team.FacilityId == facilityId && team.IsActive
                && (!isSensitive || context.RequestCategoryTeams.Any(
                    link => link.CategoryId == kind.CategoryId && link.TeamId == teamId)), cancellationToken))
        {
            return "teamId";
        }

        return assignment.DepartmentId is { } departmentId && (assignment.TeamId is not null || isSensitive
            || !await context.Departments.AnyAsync(
                department => department.Id == departmentId && department.IsActive, cancellationToken))
            ? "departmentId"
            : null;
    }
}
