using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Maintenance;

/// <summary>What people and the worker read in the same way.</summary>
internal static class MaintenanceQueries
{
    /// <summary>The newest published revision of each plan.</summary>
    public static IQueryable<MaintenancePlanRevision> CurrentRevisions(this ProteoDbContext context) =>
        context.MaintenancePlanRevisions.Where(row => row.PublishedAt != null && !context.MaintenancePlanRevisions
            .Any(later => later.PlanId == row.PlanId && later.PublishedAt != null && later.Number > row.Number));

    /// <summary>
    /// Whether the published revision or the draft of a plan names the category. A suspended plan counts too, because it
    /// can go on. Holds only while the organization is held, as it is when a plan is written.
    /// </summary>
    public static Task<bool> IsPlannedAsync(
        this ProteoDbContext context, Guid categoryId, CancellationToken cancellationToken) =>
        context.MaintenancePlanRevisions.AnyAsync(
            row => row.CategoryId == categoryId && !context.MaintenancePlanRevisions.Any(later =>
                later.PlanId == row.PlanId && later.PublishedAt != null && later.Number > row.Number),
            cancellationToken);

    /// <summary>
    /// The records that decide which periods are open. Whoever changes them holds the plan, so they stay as they are read.
    /// </summary>
    public static IQueryable<MaintenanceOccurrence> OpenOccurrences(this ProteoDbContext context) =>
        context.MaintenanceOccurrences.Where(row => row.State == MaintenanceOccurrenceState.Planned
            || context.MaintenancePlans.Any(plan => plan.Id == row.PlanId
                && (plan.LastOn == null || row.PeriodOn > plan.LastOn)));

    public static async Task<MaintenancePeriods> ReadPeriodsAsync(
        this ProteoDbContext context, MaintenancePlan plan, CancellationToken cancellationToken) =>
        new(plan, await context.OpenOccurrences().Where(row => row.PlanId == plan.Id).ToListAsync(cancellationToken));
}
