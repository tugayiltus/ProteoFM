using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>Which plans a person asks for. The text is looked for in the title of the plan and in the asset.</summary>
public sealed record MaintenancePlanFilter(string? Search, Guid? FacilityId, Guid? AssetId, MaintenancePlanState? State);

/// <summary>Shows the plans to people who plan work at the site of the asset.</summary>
public sealed class MaintenanceReader(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, MaintenanceNames names)
{
    public Task<Page<MaintenancePlanItem>> ListAsync(
        ActiveSession active, MaintenancePlanFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var matches = WithText(
                InState(Within(scope, filter.FacilityId, filter.AssetId), filter.State), filter.Search);
            var plans = await matches.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var ids = plans.ConvertAll(row => row.Id);
            var revisions = (await context.MaintenancePlanRevisions.AsNoTracking().Where(row => ids.Contains(row.PlanId))
                .ToListAsync(token)).ToLookup(row => row.PlanId);
            var shown = plans.ConvertAll(plan => (Plan: plan, Revision: ShownOf(revisions[plan.Id])));
            var labels = await names.ReadAsync(shown.ConvertAll(row => row.Revision), token);
            var places = await names.ReadAssetsAsync(plans.ConvertAll(row => row.AssetId), token);
            return new Page<MaintenancePlanItem>(
                shown.ConvertAll(row => new MaintenancePlanItem(
                    row.Plan.Id, row.Revision.Title, places[row.Plan.AssetId].Reference, places[row.Plan.AssetId].FacilityId,
                    StateOf(row.Plan, row.Revision), revisions[row.Plan.Id].Any(one => one.PublishedAt is null),
                    row.Revision.Unit, row.Revision.Every, row.Revision.StartsOn, row.Revision.EndsOn,
                    row.Revision.LocalMinute, row.Revision.TimeZone, row.Revision.EstimateMinutes,
                    labels.MaintainerOf(row.Revision), NextDueOf(row.Plan, row.Revision))),
                await matches.CountAsync(token));
        }, cancellationToken);
    }

    public Task<MaintenancePlanDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageWorkOrders,
            async (scope, token) => await DescribeAsync(await FindAsync(scope, id, token), token), cancellationToken);

    internal async Task<MaintenancePlan> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await Within(scope).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    /// <summary>The plans whose asset stands in a site of the person now.</summary>
    internal IQueryable<MaintenancePlan> Within(AccessScope scope, Guid? facilityId = null, Guid? assetId = null)
    {
        var places = assets.Within(scope)
            .Where(row => (facilityId == null || row.FacilityId == facilityId) && (assetId == null || row.Id == assetId));
        return context.MaintenancePlans.AsNoTracking().Where(row => places.Any(asset => asset.Id == row.AssetId));
    }

    internal static MaintenancePlanState StateOf(MaintenancePlan plan, MaintenancePlanRevision shown) =>
        shown.PublishedAt is null ? MaintenancePlanState.Draft
        : plan.SuspendedAt is not null ? MaintenancePlanState.Suspended
        : plan.NextAt is null ? MaintenancePlanState.Finished
        : MaintenancePlanState.Active;

    internal static DateTimeOffset? NextDueOf(MaintenancePlan plan, MaintenancePlanRevision shown) =>
        plan.SuspendedAt is null ? plan.NextAt?.AddDays(shown.WarningDays) : null;

    internal async Task<MaintenancePlanDetails> DescribeAsync(MaintenancePlan plan, CancellationToken cancellationToken)
    {
        var rows = await context.MaintenancePlanRevisions.AsNoTracking().Where(row => row.PlanId == plan.Id)
            .OrderByDescending(row => row.Number).ToListAsync(cancellationToken);
        var labels = await names.ReadAsync(rows, cancellationToken);
        var users = await names.ReadUsersAsync(
            [.. rows.Select(row => (Guid?)row.CreatedBy), plan.SuspendedBy], cancellationToken);
        var asset = (await names.ReadAssetsAsync([plan.AssetId], cancellationToken))[plan.AssetId];
        var revisions = rows.ConvertAll(row => new MaintenanceRevisionDetails(
            row.Number, MaintenanceTerms.Of(row), labels.Categories[row.CategoryId], labels.WorkTypes[row.WorkTypeId],
            labels.MaintainerOf(row), labels.ProcedureOf(row), row.Reason, row.PublishedAt,
            users.GetValueOrDefault(row.CreatedBy), row.CreatedAt));
        var shown = ShownOf(rows);
        return new MaintenancePlanDetails(
            plan.Id, plan.Version, asset.Reference, asset.FacilityId, StateOf(plan, shown), NextDueOf(plan, shown),
            plan.SuspendedAt, plan.SuspendedBy is { } user ? users.GetValueOrDefault(user) : null, plan.SuspensionReason,
            revisions.Find(row => row.PublishedAt is not null), revisions.Find(row => row.PublishedAt is null), revisions);
    }

    /// <summary>What a plan shows: the published revision that counts, or its first draft.</summary>
    private static MaintenancePlanRevision ShownOf(IEnumerable<MaintenancePlanRevision> rows) =>
        rows.OrderByDescending(row => row.PublishedAt is not null).ThenByDescending(row => row.Number).First();

    private IQueryable<MaintenancePlan> WithText(IQueryable<MaintenancePlan> plans, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return plans;
        }

        var pattern = SearchPattern.Containing(search);
        var published = context.CurrentRevisions();
        // The title that the list shows: the published one, or the one of the first draft.
        var titles = context.MaintenancePlanRevisions.Where(row =>
            published.Any(one => one.Id == row.Id) || !published.Any(one => one.PlanId == row.PlanId));
        return plans.Where(plan =>
            titles.Any(row => row.PlanId == plan.Id
                && EF.Functions.ILike(row.Title.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape))
            || context.Assets.Any(asset => asset.Id == plan.AssetId
                && (EF.Functions.ILike(asset.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(asset.Code.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape))));
    }

    private IQueryable<MaintenancePlan> InState(IQueryable<MaintenancePlan> plans, MaintenancePlanState? state)
    {
        var published = context.CurrentRevisions();
        return state switch
        {
            MaintenancePlanState.Draft => plans.Where(row => !published.Any(one => one.PlanId == row.Id)),
            MaintenancePlanState.Suspended => plans.Where(row => row.SuspendedAt != null),
            MaintenancePlanState.Finished => plans.Where(row =>
                row.SuspendedAt == null && row.NextAt == null && published.Any(one => one.PlanId == row.Id)),
            MaintenancePlanState.Active => plans.Where(row => row.SuspendedAt == null && row.NextAt != null),
            _ => plans,
        };
    }
}
