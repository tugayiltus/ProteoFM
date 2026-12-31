using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.WorkPermits;

internal static class PermitQueries
{
    /// <summary>The types that this work needs, because of its kind, its category or itself.</summary>
    public static IQueryable<WorkPermitRequirement> PermitRequirementsOf(this ProteoDbContext context, WorkOrder work) =>
        context.WorkPermitRequirements.Where(row => row.LiftedAt == null && (row.WorkTypeId == work.WorkTypeId
            || (row.CategoryId != null && row.CategoryId == work.CategoryId) || row.WorkOrderId == work.Id));

    /// <summary>
    /// The one rule about who may not decide on the safety of a work order. It holds for the review, the approval, the refusal
    /// and the closing of its permits, and for lifting a need. A person has a part who has asked for a permit of the work, who
    /// is in the crew of one, who has or ever had the work, or who has recorded time on it. It looks at the person, so a
    /// second role changes nothing.
    /// </summary>
    public static async Task<bool> HasPartAsync(
        this ProteoDbContext context, WorkOrder work, Guid userId, CancellationToken cancellationToken)
    {
        var permits = context.WorkPermits.Where(row => row.WorkOrderId == work.Id);
        if (await permits.AnyAsync(row => row.ApplicantId == userId, cancellationToken)
            || await context.TimeEntries.AnyAsync(
                row => row.WorkOrderId == work.Id && row.UserId == userId, cancellationToken))
        {
            return true;
        }

        var member = await context.Memberships.Where(row => row.UserId == userId).Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(cancellationToken);
        return member is { } own && (own == work.AssigneeId
            || await context.WorkPermitCrew.AnyAsync(
                row => row.MembershipId == own && permits.Any(permit => permit.Id == row.PermitId), cancellationToken)
            || await AssignmentRecord.NamesAsync(
                context, context.WorkOrders.Where(row => row.Id == work.Id), own, cancellationToken));
    }

    /// <summary>The version that a new permit of the type gets. Null before the first one.</summary>
    public static Task<WorkPermitTypeVersion?> NewestPermitTermsAsync(
        this ProteoDbContext context, Guid typeId, CancellationToken cancellationToken) =>
        context.WorkPermitTypeVersions.AsNoTracking().Where(row => row.PermitTypeId == typeId)
            .OrderByDescending(row => row.Number).FirstOrDefaultAsync(cancellationToken);

    /// <summary>The crew members who do not have every one of the skills. Skills out of use are needed by nobody.</summary>
    public static async Task<HashSet<Guid>> UnqualifiedAsync(
        this ProteoDbContext context, IReadOnlyCollection<Guid> crew, IReadOnlyCollection<Guid> skillIds,
        CancellationToken cancellationToken)
    {
        var needed = await context.Skills.Where(row => row.IsActive && skillIds.Contains(row.Id))
            .Select(row => row.Id).ToListAsync(cancellationToken);
        if (needed.Count == 0)
        {
            return [];
        }

        var known = await context.WorkforceProfiles.AsNoTracking().Where(row => crew.Contains(row.MembershipId))
            .ToDictionaryAsync(row => row.MembershipId, row => row.SkillIds, cancellationToken);
        return [.. crew.Where(member => needed.Except(known.GetValueOrDefault(member) ?? []).Any())];
    }
}
