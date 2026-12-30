using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>The figures of the work that a person sees. They may overlap, so they are never added up.</summary>
/// <param name="WaitingForApproval">Empty for somebody who decides about no request.</param>
/// <param name="Completed">What was closed in the period.</param>
/// <param name="Cancelled">What was cancelled in the period.</param>
/// <param name="AsOf">When the figures were read.</param>
public sealed record WorkOrderSummary(
    int Open, int Unassigned, int Overdue, int DueToday, int? WaitingForApproval, int Completed, int Cancelled,
    DateTimeOffset AsOf);

public sealed record WorkTypeCount(WorkTypeReference WorkType, int Count);

/// <param name="Id">The asset.</param>
/// <param name="OperatingStatus">Why it needs attention.</param>
public sealed record CriticalAsset(Guid Id, string Code, string Name, OperatingStatus OperatingStatus);

/// <param name="Total">All critical assets in use.</param>
/// <param name="NotRunning">How many of them are down, faulty or in maintenance.</param>
/// <param name="Assets">The first of those that do not run.</param>
public sealed record CriticalAssetSummary(int Total, int NotRunning, IReadOnlyList<CriticalAsset> Assets);

/// <summary>Something that the person may do. The page offers nothing else.</summary>
public enum DashboardShortcut
{
    TodaysWork,
    AllWork,
    NewWorkOrder,
    Approvals,
    NewRequest,
    InviteMember,
    Reports,
    Activity,
    ScanLabel,
}

/// <summary>The start page. A part is empty when the person has no right for it at the chosen site.</summary>
/// <param name="DueToday">The first open work that is due today at its site.</param>
/// <param name="RepairTime">Only for people who read reports.</param>
/// <param name="Activities">The latest events of the records that the person may open.</param>
public sealed record Dashboard(
    WorkOrderSummary? Summary, IReadOnlyList<WorkOrderItem> DueToday, IReadOnlyList<WorkTypeCount> OpenByWorkType,
    CriticalAssetSummary? CriticalAssets, RepairTime? RepairTime, IReadOnlyList<ActivityItem> Activities,
    IReadOnlyList<DashboardShortcut> Shortcuts);

public sealed class DashboardService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, AssetReader assets,
    WorkOrderReportService reports, ActivityService activities, TimeProvider clock)
{
    /// <summary>The page shows a few records and leads to the lists for the rest.</summary>
    private const int ShownRecords = 5;

    private static readonly (DashboardShortcut Shortcut, Permission Permission)[] Shortcuts =
    [
        (DashboardShortcut.TodaysWork, Permission.ViewWorkOrders),
        (DashboardShortcut.AllWork, Permission.ViewWorkOrders),
        (DashboardShortcut.NewWorkOrder, Permission.ManageWorkOrders),
        (DashboardShortcut.Approvals, Permission.ManageWorkOrders),
        (DashboardShortcut.NewRequest, Permission.CreateRequests),
        (DashboardShortcut.InviteMember, Permission.ManageMembers),
        (DashboardShortcut.Reports, Permission.ViewReports),
        (DashboardShortcut.Activity, Permission.ViewWorkOrders),
        (DashboardShortcut.ScanLabel, Permission.ViewAssetNames),
    ];

    public Task<WorkOrderSummary> ReadSummaryAsync(
        ActiveSession active, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        return access.ExecuteForMemberAsync(
            active, (grants, token) => SummarizeAsync(grants, active.UserId, filter, token), cancellationToken);
    }

    /// <param name="active">The person whose rights decide about each part.</param>
    /// <param name="facilityId">One site, or null for all that the person works at.</param>
    /// <param name="period">The days for completed and cancelled work, or null for today.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public Task<Dashboard> ReadAsync(
        ActiveSession active, Guid? facilityId, WorkPeriod? period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var filter = new WorkOrderFilter(FacilityId: facilityId, Period: period ?? WorkPeriod.Today);
            var seesWork = ScopeAt(grants, Permission.ViewWorkOrders, facilityId) is not null;
            return new Dashboard(
                seesWork ? await SummarizeAsync(grants, active.UserId, filter, token) : null,
                seesWork ? await ReadDueTodayAsync(grants, active.UserId, filter, token) : [],
                seesWork ? await CountByTypeAsync(grants, active.UserId, filter, token) : [],
                ScopeAt(grants, Permission.ViewAssets, facilityId) is { } scope
                    ? await ReadCriticalAssetsAsync(scope, facilityId, token)
                    : null,
                ScopeAt(grants, Permission.ViewReports, facilityId) is null
                    ? null
                    : await reports.ReadRepairTimeAsync(grants, active.UserId, filter, token),
                ActivityService.CanRead(grants)
                    ? await activities.ReadLatestAsync(grants, active.UserId, facilityId, ShownRecords, token)
                    : [],
                [.. Shortcuts.Where(row => AccessRules.ScopeOf(grants, row.Permission) is not null)
                    .Select(row => row.Shortcut)]);
        }, cancellationToken);
    }

    /// <summary>Where the grants give a permission, or null when they do not give it at the chosen site.</summary>
    private static AccessScope? ScopeAt(IReadOnlyCollection<AccessGrant> grants, Permission permission, Guid? facilityId)
    {
        var scope = AccessRules.ScopeOf(grants, permission);
        return facilityId is { } site && scope?.Includes(site) is false ? null : scope;
    }

    private async Task<WorkOrderSummary> SummarizeAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        async Task<int> CountAsync(WorkMeasure measure) =>
            await (await works.QueryAsync(grants, userId, filter with { Measure = measure }, cancellationToken))
                .CountAsync(cancellationToken);
        return new WorkOrderSummary(
            await CountAsync(WorkMeasure.Open), await CountAsync(WorkMeasure.Unassigned),
            await CountAsync(WorkMeasure.Overdue), await CountAsync(WorkMeasure.DueToday),
            ScopeAt(grants, Permission.ManageWorkOrders, filter.FacilityId) is null
                ? null
                : await CountAsync(WorkMeasure.WaitingForApproval),
            await CountAsync(WorkMeasure.Completed), await CountAsync(WorkMeasure.Cancelled), clock.GetUtcNow());
    }

    private async Task<IReadOnlyList<WorkOrderItem>> ReadDueTodayAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        var rows = await works.QueryAsync(
            grants, userId, filter with { Measure = WorkMeasure.DueToday }, cancellationToken);
        return await works.ToItemsAsync(
            await rows.OrderByDescending(row => row.Priority == WorkPriority.VeryHigh)
                .ThenByDescending(row => row.Priority == WorkPriority.High)
                .ThenByDescending(row => row.Year).ThenByDescending(row => row.Sequence)
                .Take(ShownRecords).ToListAsync(cancellationToken),
            cancellationToken);
    }

    private async Task<IReadOnlyList<WorkTypeCount>> CountByTypeAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        var rows = await works.QueryAsync(
            grants, userId, filter with { Measure = WorkMeasure.Open }, cancellationToken);
        var counts = await rows.GroupBy(row => row.WorkTypeId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var ids = counts.Keys.ToArray();
        var types = await context.WorkTypes.Where(row => ids.Contains(row.Id))
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name)).ToListAsync(cancellationToken);
        return
        [
            .. types.Select(type => new WorkTypeCount(type, counts[type.Id]))
                .OrderByDescending(row => row.Count).ThenBy(row => row.WorkType.Id),
        ];
    }

    private async Task<CriticalAssetSummary> ReadCriticalAssetsAsync(
        AccessScope scope, Guid? facilityId, CancellationToken cancellationToken)
    {
        var critical = assets.Within(scope).Where(row => row.IsActive && row.SampleSetId == null
            && row.Criticality == Criticality.Critical
            && (facilityId == null || row.FacilityId == facilityId));
        var stopped = critical.Where(row => row.OperatingStatus == OperatingStatus.Down
            || row.OperatingStatus == OperatingStatus.Faulty || row.OperatingStatus == OperatingStatus.InMaintenance);
        return new CriticalAssetSummary(
            await critical.CountAsync(cancellationToken), await stopped.CountAsync(cancellationToken),
            await stopped.OrderBy(row => row.Code).ThenBy(row => row.Id).Take(ShownRecords)
                .Select(row => new CriticalAsset(row.Id, row.Code, row.Name, row.OperatingStatus))
                .ToListAsync(cancellationToken));
    }
}
