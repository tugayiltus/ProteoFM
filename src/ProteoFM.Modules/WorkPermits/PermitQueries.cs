using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.WorkPermits;

internal static class PermitQueries
{
    /// <summary>The types that this work needs, because of its kind, its category or itself.</summary>
    public static IQueryable<WorkPermitRequirement> PermitRequirementsOf(this ProteoDbContext context, WorkOrder work) =>
        context.WorkPermitRequirements.Where(row => row.WorkTypeId == work.WorkTypeId
            || (row.CategoryId != null && row.CategoryId == work.CategoryId) || row.WorkOrderId == work.Id);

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
