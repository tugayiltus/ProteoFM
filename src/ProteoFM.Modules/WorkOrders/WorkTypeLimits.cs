using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>The one rule about work types and people (ADR-0054). Everything that shows or gives work asks here.</summary>
internal static class WorkTypeLimits
{
    /// <summary>
    /// The work that no limit hides from a person: neither the types that they may see, nor a sensitive category that they
    /// do not handle. The roles are checked elsewhere.
    /// </summary>
    public static IQueryable<WorkOrder> Within(
        this IQueryable<WorkOrder> rows, ProteoDbContext context, Guid userId) =>
        rows.WithinTypes(context, userId).WithoutForeignSensitive(context, userId);

    /// <summary>
    /// The work of the types that a person may see, also of sensitive categories. Only for places that show no more of such
    /// work than its number, its state and its team, and for the duties of a person.
    /// </summary>
    public static IQueryable<WorkOrder> WithinTypes(
        this IQueryable<WorkOrder> rows, ProteoDbContext context, Guid userId)
    {
        var limits = context.LimitsOf(userId);
        return rows.Where(row => !limits.Any() || limits.Any(limit => limit.WorkTypeId == row.WorkTypeId));
    }

    /// <summary>The members who may have work of a type. Without a type nobody is left out.</summary>
    public static IQueryable<Membership> Doing(
        this IQueryable<Membership> members, ProteoDbContext context, Guid? workTypeId) =>
        workTypeId is null
            ? members
            : members.Where(member => !context.WorkTypeGrants.Any(limit => limit.MembershipId == member.Id)
                || context.WorkTypeGrants.Any(
                    limit => limit.MembershipId == member.Id && limit.WorkTypeId == workTypeId));

    /// <summary>The types of a person, or nothing when the person has no limit.</summary>
    public static async Task<IReadOnlySet<Guid>?> ReadLimitsAsync(
        this ProteoDbContext context, Guid userId, CancellationToken cancellationToken)
    {
        var types = await context.LimitsOf(userId).Select(limit => limit.WorkTypeId).ToListAsync(cancellationToken);
        return types.Count == 0 ? null : types.ToHashSet();
    }

    /// <summary>Nobody creates work, or moves it to a type, that they may not see.</summary>
    public static async Task RequireWorkTypeAsync(
        this ProteoDbContext context, Guid userId, Guid workTypeId, CancellationToken cancellationToken)
    {
        if (await context.ReadLimitsAsync(userId, cancellationToken) is { } limits && !limits.Contains(workTypeId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "work_type_grant.not_allowed");
        }
    }

    private static IQueryable<WorkTypeGrant> LimitsOf(this ProteoDbContext context, Guid userId)
    {
        var mine = context.MembershipsOf(userId);
        return context.WorkTypeGrants.Where(limit => mine.Contains(limit.MembershipId));
    }
}
