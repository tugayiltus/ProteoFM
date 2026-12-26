using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Controls;

/// <param name="Mine">Only those that the person makes.</param>
public sealed record ControlPlanFilter(
    bool Mine, Guid? FacilityId, Guid? AssetId, ControlType? Type, ControlPlanState? State);

/// <summary>Shows the control plans to people who may see the asset.</summary>
public sealed class ControlPlanReader(
    ProteoDbContext context, OrganizationAccess access, ControlAssets assets, PersonDirectory people)
{
    /// <summary>What is due first stands first.</summary>
    public Task<Page<ControlPlanItem>> ListAsync(
        ActiveSession active, ControlPlanFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var mine = context.MembershipsOf(active.UserId);
            var rows = InState(
                    Within(scope, filter.FacilityId, filter.AssetId), filter.State, await assets.DatedAsync(0, token))
                .Where(row => (filter.Type == null || row.Type == filter.Type)
                    && (!filter.Mine || mine.Any(id => id == row.InspectorId)));
            var found = await rows.OrderByDescending(row => row.IsActive).ThenBy(row => row.NextDueOn).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ControlPlanItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ControlPlanItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ViewAssets,
            async (scope, token) => await DescribeAsync(await FindAsync(scope, id, token), token), cancellationToken);

    /// <summary>The latest control first.</summary>
    public Task<Page<ControlRecordItem>> ReadRecordsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            await FindAsync(scope, id, token);
            var rows = context.ControlRecords.AsNoTracking().Where(row => row.PlanId == id);
            var found = await rows.OrderByDescending(row => row.PerformedOn).ThenByDescending(row => row.RecordedAt)
                .ThenByDescending(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var inspectors = await ReadPeopleAsync(found.Select(row => row.InspectorId), token);
            var users = await assets.ReadUsersAsync([.. found.Select(row => row.RecordedBy).Distinct()], token);
            return new Page<ControlRecordItem>(
                found.ConvertAll(row => new ControlRecordItem(
                    row.Id, row.DueOn, row.PerformedOn, row.Outcome, PersonOf(inspectors, row.InspectorId),
                    row.OutsideBody, row.Note, users.GetValueOrDefault(row.RecordedBy), row.RecordedAt)),
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    internal async Task<ControlPlan> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await Within(scope).SingleOrDefaultAsync(row => row.Id == id, cancellationToken) ?? throw ControlRefusals.NotFound();

    internal async Task<ControlPlanItem> DescribeAsync(ControlPlan plan, CancellationToken cancellationToken) =>
        (await DescribeAsync([plan], cancellationToken))[0];

    private static PersonItem? PersonOf(IReadOnlyDictionary<Guid, PersonItem> found, Guid? id) =>
        id is { } known ? found.GetValueOrDefault(known) : null;

    /// <summary>The plans whose asset stands in a site of the person now.</summary>
    internal IQueryable<ControlPlan> Within(AccessScope scope, Guid? facilityId = null, Guid? assetId = null)
    {
        var places = assets.Within(scope, facilityId, assetId);
        return context.ControlPlans.AsNoTracking().Where(row => places.Any(asset => asset.Id == row.AssetId));
    }

    private static IQueryable<ControlPlan> InState(
        IQueryable<ControlPlan> plans, ControlPlanState? state, IQueryable<ControlAssets.DatedAsset> dated) =>
        state switch
        {
            ControlPlanState.Inactive => plans.Where(row => !row.IsActive),
            ControlPlanState.Overdue => plans.Where(
                row => row.IsActive && dated.Any(asset => asset.Id == row.AssetId && row.NextDueOn < asset.Day)),
            ControlPlanState.DueSoon => plans.Where(row =>
                row.IsActive && dated.Any(asset => asset.Id == row.AssetId && row.NextDueOn >= asset.Day
                    && row.NextDueOn.AddDays(-row.ReminderDays) <= asset.Day)),
            ControlPlanState.Planned => plans.Where(row =>
                row.IsActive && dated.Any(asset => asset.Id == row.AssetId
                    && row.NextDueOn.AddDays(-row.ReminderDays) > asset.Day)),
            _ => plans,
        };

    private static ControlPlanState StateOf(ControlPlan plan, DateOnly today) =>
        !plan.IsActive ? ControlPlanState.Inactive
        : plan.NextDueOn < today ? ControlPlanState.Overdue
        : plan.NextDueOn.AddDays(-plan.ReminderDays) <= today ? ControlPlanState.DueSoon
        : ControlPlanState.Planned;

    private async Task<IReadOnlyList<ControlPlanItem>> DescribeAsync(
        List<ControlPlan> plans, CancellationToken cancellationToken)
    {
        var ids = plans.ConvertAll(row => row.Id);
        var places = await assets.ReadAsync([.. plans.Select(row => row.AssetId).Distinct()], cancellationToken);
        var inspectors = await ReadPeopleAsync(plans.Select(row => row.InspectorId), cancellationToken);
        var latest = (await context.ControlPlans.AsNoTracking().Where(plan => ids.Contains(plan.Id))
            .Select(plan => context.ControlRecords.Where(row => row.PlanId == plan.Id)
                .OrderByDescending(row => row.PerformedOn).ThenByDescending(row => row.RecordedAt)
                .ThenByDescending(row => row.Id).FirstOrDefault())
            .ToListAsync(cancellationToken)).OfType<ControlRecord>().ToDictionary(row => row.PlanId);
        return plans.ConvertAll(row =>
        {
            var (reference, facilityId, today) = places[row.AssetId];
            var last = latest.GetValueOrDefault(row.Id);
            return new ControlPlanItem(
                row.Id, row.Version, reference, facilityId, row.Title, row.Type, PersonOf(inspectors, row.InspectorId),
                row.OutsideBody, row.Standard, row.Unit, row.Every, row.NextDueOn, row.ReminderDays,
                StateOf(row, today),
                last?.PerformedOn, last?.Outcome);
        });
    }

    private async Task<IReadOnlyDictionary<Guid, PersonItem>> ReadPeopleAsync(
        IEnumerable<Guid?> memberIds, CancellationToken cancellationToken) =>
        (await people.ReadAsync([.. memberIds.OfType<Guid>().Distinct()], cancellationToken)).ToDictionary(row => row.Id);
}
