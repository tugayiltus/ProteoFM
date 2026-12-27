using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>How much work is in each step now. Every record is in one step at most.</summary>
public sealed record StageCounts(int New, int Read, int Started, int Completed);

public sealed record DepartmentStages(Guid Id, string Name, StageCounts Stages);

/// <summary>How much work is in each column of the board. Every record is in one of them.</summary>
public sealed record ColumnCounts(
    int New, int Read, int Started, int Paused, int Finished, int Cancelled, int Postponed, int InReview);

/// <summary>The work of one person or of one department.</summary>
/// <param name="Id">Empty for the work that has none.</param>
/// <param name="Name">Empty for the work that has none.</param>
/// <param name="Total">The sum of the columns.</param>
public sealed record WorkShare(Guid? Id, string? Name, int Total, ColumnCounts Columns);

/// <summary>
/// The work of some days, once by its state, once by its person and once by the department that holds it. All three come
/// from the same rows as the list, so each of them adds up to the total of the list (ADR-0064).
/// </summary>
/// <param name="Rejected">Requests that were rejected on these days. They are in no other figure.</param>
/// <param name="WaitingForApproval">Requests that wait, in no other figure. Empty for somebody who decides about none.</param>
/// <param name="People">Work without a person comes first, then the people by name.</param>
/// <param name="Departments">The departments by name. Work that a team or nobody holds comes last.</param>
public sealed record WorkDistribution(
    int Total, ColumnCounts Columns, int Rejected, int? WaitingForApproval, IReadOnlyList<WorkShare> People,
    IReadOnlyList<WorkShare> Departments);

/// <summary>The open work of one relation. The relations may overlap, so they are never added up.</summary>
public sealed record WorkGroupCount(WorkOrderGroup Group, int Open);

/// <param name="Waiting">Work that nobody has begun or read.</param>
/// <param name="Completed">What was closed on the last seven days of each site.</param>
public sealed record WorkTypeFigures(WorkTypeReference WorkType, int Waiting, int Completed);

public enum RepairTargetState
{
    /// <summary>No completed repair had a promised time. That is not a success.</summary>
    NoData,
    Reached,
    Missed,
}

/// <summary>The time that repairs took beside the time that the policy promised for the same work.</summary>
/// <param name="ActualHours">Empty without data.</param>
/// <param name="TargetHours">Empty without data.</param>
/// <param name="Count">The completed repairs with a promise.</param>
public sealed record RepairTarget(double? ActualHours, double? TargetHours, int Count, RepairTargetState State);

/// <summary>How much an important asset needs a look.</summary>
public enum AssetWarning
{
    None,

    /// <summary>It runs, but the repair of a fault is still open.</summary>
    Watch,

    /// <summary>It does not run.</summary>
    Alert,
}

/// <param name="LastFaultAt">When the last repair that the person sees was entered. Empty without one.</param>
public sealed record AssetFault(
    Guid Id, string Code, string Name, OperatingStatus OperatingStatus, DateTimeOffset? LastFaultAt,
    AssetWarning Warning);

/// <summary>
/// The work of the start page. Each figure counts what the list shows for the same choice, so a card opens the records
/// that it counted.
/// </summary>
/// <param name="Period">Of the days that the person chose, or of today.</param>
/// <param name="Departments">Of the same days, for the departments that hold work.</param>
/// <param name="Groups">The relations of the person who asks. All of them together count every record once.</param>
/// <param name="CompletedSince">
/// The first of the last seven days at the site. Without a site the earliest one, because the date is not the same everywhere.
/// </param>
/// <param name="HighPriority">Open work with a high priority.</param>
/// <param name="VeryHighPriority">Open work with a very high priority.</param>
/// <param name="WaitingForApproval">Empty for somebody who decides about no request.</param>
/// <param name="RepairTarget">Only for people who read reports.</param>
/// <param name="CriticalAssets">Empty for people who see no assets. Those that do not run come first.</param>
public sealed record WorkOverview(
    StageCounts Today, StageCounts AllTime, StageCounts Period, IReadOnlyList<DepartmentStages> Departments,
    IReadOnlyList<WorkGroupCount> Groups, IReadOnlyList<WorkTypeFigures> Types, DateOnly CompletedSince,
    int HighPriority, int VeryHighPriority, int? WaitingForApproval, RepairTarget? RepairTarget,
    IReadOnlyList<AssetFault> CriticalAssets);

/// <param name="Due">Open work that is due on this day at its site.</param>
/// <param name="Completed">What was closed on this day.</param>
public sealed record WorkDay(DateOnly Date, int Due, int Completed);

/// <summary>Reads the figures of the start page for managers and technicians, and those of the week.</summary>
public sealed class WorkOverviewService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, WorkOrderReportService reports,
    AssetReader assets, PersonDirectory people, TimeProvider clock)
{
    private const int DaysOfWeek = 7;
    private const int ShownAssets = 5;

    /// <param name="active">The person whose rights decide about each part.</param>
    /// <param name="facilityId">One site, or null for all that the person works at.</param>
    /// <param name="period">The days that the person chose, or null for today.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public Task<WorkOverview> ReadAsync(
        ActiveSession active, Guid? facilityId, WorkPeriod? period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var person = new Reading(grants, active.UserId, new WorkOrderFilter(FacilityId: facilityId));
            var chosen = person.Filter with { Period = period ?? WorkPeriod.Today };
            var open = person.Filter with { Measure = WorkMeasure.Open };
            return new WorkOverview(
                await StagesAsync(person, person.Filter with { Period = WorkPeriod.Today }, token),
                await StagesAsync(person, person.Filter, token),
                await StagesAsync(person, chosen, token),
                await ReadDepartmentStagesAsync(person, chosen, token),
                await ReadGroupsAsync(person, open, token),
                await ReadTypesAsync(person, token),
                await ReadFirstDayAsync(
                    WorkPeriod.LastWeek, ScopeAt(grants, Permission.ViewWorkOrders, facilityId), facilityId, token),
                await CountAsync(person, open with { Priority = WorkPriority.High }, token),
                await CountAsync(person, open with { Priority = WorkPriority.VeryHigh }, token),
                ScopeAt(grants, Permission.ManageWorkOrders, facilityId) is null
                    ? null
                    : await CountAsync(
                        person, person.Filter with { Measure = WorkMeasure.WaitingForApproval }, token),
                ScopeAt(grants, Permission.ViewReports, facilityId) is null
                    ? null
                    : await reports.ReadRepairTargetAsync(grants, active.UserId, chosen, token),
                ScopeAt(grants, Permission.ViewAssets, facilityId) is { } scope
                    ? await ReadAssetsAsync(person, scope, token)
                    : []);
        }, cancellationToken);
    }

    /// <summary>Seven days from the first one on. The person decides with which day their week begins.</summary>
    /// <param name="active">The person who sees the work.</param>
    /// <param name="filter">Which work counts. Its own days and its measure are not read.</param>
    /// <param name="first">The first day.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public Task<IReadOnlyList<WorkDay>> ReadWeekAsync(
        ActiveSession active, WorkOrderFilter filter, DateOnly first, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        return access.ExecuteForMemberAsync<IReadOnlyList<WorkDay>>(active, async (grants, token) =>
        {
            var person = new Reading(grants, active.UserId, filter);
            var days = new List<WorkDay>();
            foreach (var day in Enumerable.Range(0, DaysOfWeek).Select(first.AddDays))
            {
                var there = filter with { Period = WorkPeriod.Read(null, day, day) };
                days.Add(new WorkDay(
                    day,
                    await CountAsync(person, there with { Measure = WorkMeasure.Due }, token),
                    await CountAsync(person, there with { Measure = WorkMeasure.Completed }, token)));
            }

            return days;
        }, cancellationToken);
    }

    /// <summary>The work of the board: how much is in each column, with each person and with each department.</summary>
    /// <param name="active">The person who sees the work.</param>
    /// <param name="filter">Which work counts. Without days, that of today.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public Task<WorkDistribution> ReadDistributionAsync(
        ActiveSession active, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var chosen = filter with { Period = filter.Period ?? WorkPeriod.Today };
            var person = new Reading(grants, active.UserId, chosen);
            var cells = await ReadCellsAsync(person, chosen, token);
            var assignees = cells.Select(cell => cell.AssigneeId).OfType<Guid>().Distinct().ToArray();
            var named = await people.ReadSortedAsync(assignees, active.Language, token);
            var departments = (await ReadDepartmentsAsync(cells, token))
                .ConvertAll(row => ShareOf(row.Id, row.Name, cells.Where(cell => cell.DepartmentId == row.Id)));
            WorkCell[] free = [.. cells.Where(cell => cell.AssigneeId is null)];
            WorkCell[] held = [.. cells.Where(cell => cell.DepartmentId is null)];
            return new WorkDistribution(
                cells.Sum(cell => cell.Count), ColumnsOf(cells),
                await CountAsync(person, chosen with { Column = WorkColumn.Rejected }, token),
                ScopeAt(grants, Permission.ManageWorkOrders, filter.FacilityId) is null
                    ? null
                    : await CountAsync(person, chosen with { Measure = WorkMeasure.WaitingForApproval }, token),
                [
                    ShareOf(null, null, free),
                    .. named.Select(row => ShareOf(row.Id, row.Name, cells.Where(cell => cell.AssigneeId == row.Id))),
                ],
                held.Length == 0 ? departments : [.. departments, ShareOf(null, null, held)]);
        }, cancellationToken);
    }

    /// <summary>Where the grants give a permission, or null when they do not give it at the chosen site.</summary>
    private static AccessScope? ScopeAt(IReadOnlyCollection<AccessGrant> grants, Permission permission, Guid? facilityId)
    {
        var scope = AccessRules.ScopeOf(grants, permission);
        return facilityId is { } site && scope?.Includes(site) is false ? null : scope;
    }

    private static StageCounts Sum(IEnumerable<(WorkOrderStatus Status, int Count)> rows)
    {
        var stages = rows.ToLookup(row => WorkLabels.StageOf(row.Status), row => row.Count);
        return new StageCounts(
            stages[WorkStage.New].Sum(), stages[WorkStage.Read].Sum(), stages[WorkStage.Started].Sum(),
            stages[WorkStage.Completed].Sum());
    }

    private async Task<DateOnly> ReadFirstDayAsync(
        WorkPeriod period, AccessScope? scope, Guid? facilityId, CancellationToken cancellationToken)
    {
        var ids = facilityId is { } site ? [site] : scope?.FacilityIds;
        var zones = await context.Facilities.Where(row => ids == null || ids.Contains(row.Id))
            .Select(row => row.TimeZone).Distinct().ToListAsync(cancellationToken);
        return zones.DefaultIfEmpty(TimeZoneInfo.Utc.Id).Min(zone => period.FirstDayIn(zone, clock.GetUtcNow()));
    }

    private async Task<int> CountAsync(Reading person, WorkOrderFilter filter, CancellationToken cancellationToken) =>
        await (await works.QueryAsync(person.Grants, person.UserId, filter, cancellationToken))
            .CountAsync(cancellationToken);

    /// <summary>The same rows as the list with a stage, only counted together.</summary>
    private async Task<IQueryable<WorkOrder>> StagedAsync(
        Reading person, WorkOrderFilter filter, CancellationToken cancellationToken) =>
        WorkMeasures.Worked(await works.QueryAsync(person.Grants, person.UserId, filter, cancellationToken));

    private async Task<StageCounts> StagesAsync(
        Reading person, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        var counts = await (await StagedAsync(person, filter, cancellationToken)).GroupBy(row => row.Status)
            .Select(group => new { group.Key, Count = group.Count() }).ToListAsync(cancellationToken);
        return Sum(counts.Select(row => (row.Key, row.Count)));
    }

    private async Task<IReadOnlyList<DepartmentStages>> ReadDepartmentStagesAsync(
        Reading person, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        var cells = await ReadCellsAsync(person, filter, cancellationToken);
        return
        [
            .. (await ReadDepartmentsAsync(cells, cancellationToken)).Select(department => new DepartmentStages(
                department.Id, department.Name,
                Sum(cells.Where(cell => cell.DepartmentId == department.Id).Select(cell => (cell.Status, cell.Count))))),
        ];
    }

    /// <summary>The one query behind the cards of the departments, the columns by person and those by state.</summary>
    private async Task<List<WorkCell>> ReadCellsAsync(
        Reading person, WorkOrderFilter filter, CancellationToken cancellationToken) =>
        await (await StagedAsync(person, filter, cancellationToken))
            .GroupBy(row => new { row.Status, row.AssigneeId, row.DepartmentId })
            .Select(group => new WorkCell(
                group.Key.Status, group.Key.AssigneeId, group.Key.DepartmentId, group.Count()))
            .ToListAsync(cancellationToken);

    private async Task<List<NamedReference>> ReadDepartmentsAsync(
        List<WorkCell> cells, CancellationToken cancellationToken)
    {
        var ids = cells.Select(cell => cell.DepartmentId).OfType<Guid>().Distinct().ToArray();
        return await context.Departments.Where(row => ids.Contains(row.Id))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new NamedReference(row.Id, row.Name))
            .ToListAsync(cancellationToken);
    }

    private static WorkShare ShareOf(Guid? id, string? name, IEnumerable<WorkCell> cells)
    {
        WorkCell[] own = [.. cells];
        return new WorkShare(id, name, own.Sum(cell => cell.Count), ColumnsOf(own));
    }

    private static ColumnCounts ColumnsOf(IEnumerable<WorkCell> cells)
    {
        var columns = cells.ToLookup(cell => WorkLabels.ColumnOf(cell.Status), cell => cell.Count);
        return new ColumnCounts(
            columns[WorkColumn.New].Sum(), columns[WorkColumn.Read].Sum(), columns[WorkColumn.Started].Sum(),
            columns[WorkColumn.Paused].Sum(), columns[WorkColumn.Finished].Sum(), columns[WorkColumn.Cancelled].Sum(),
            columns[WorkColumn.Postponed].Sum(), columns[WorkColumn.InReview].Sum());
    }

    private async Task<IReadOnlyList<WorkGroupCount>> ReadGroupsAsync(
        Reading person, WorkOrderFilter open, CancellationToken cancellationToken)
    {
        var counts = new List<WorkGroupCount>();
        foreach (var group in Enum.GetValues<WorkOrderGroup>())
        {
            counts.Add(new WorkGroupCount(
                group, await CountAsync(person, open with { Group = group }, cancellationToken)));
        }

        return counts;
    }

    private async Task<IReadOnlyList<WorkTypeFigures>> ReadTypesAsync(
        Reading person, CancellationToken cancellationToken)
    {
        async Task<Dictionary<Guid, int>> CountsAsync(WorkOrderFilter filter) =>
            await (await works.QueryAsync(person.Grants, person.UserId, filter, cancellationToken))
                .GroupBy(row => row.WorkTypeId).Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
        var waiting = await CountsAsync(person.Filter with { Stage = WorkStage.New });
        var completed = await CountsAsync(
            person.Filter with { Measure = WorkMeasure.CompletedLastSevenDays });
        var ids = waiting.Keys.Union(completed.Keys).ToArray();
        var types = await context.WorkTypes.Where(row => ids.Contains(row.Id))
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name)).ToListAsync(cancellationToken);
        return
        [
            .. types.Select(type => new WorkTypeFigures(
                    type, waiting.GetValueOrDefault(type.Id), completed.GetValueOrDefault(type.Id)))
                .OrderByDescending(row => row.Waiting).ThenByDescending(row => row.Completed)
                .ThenBy(row => row.WorkType.Id),
        ];
    }

    private async Task<IReadOnlyList<AssetFault>> ReadAssetsAsync(
        Reading person, AccessScope scope, CancellationToken cancellationToken)
    {
        var facilityId = person.Filter.FacilityId;
        var repairs = reports.Repairs(WorkMeasures.Worked(works.Visible(person.Grants, person.UserId)));
        var found = await assets.Within(scope)
            .Where(row => row.IsActive && row.SampleSetId == null && row.Criticality == Criticality.Critical
                && (facilityId == null || row.FacilityId == facilityId))
            .Select(row => new
            {
                row.Id,
                row.Code,
                row.Name,
                row.OperatingStatus,
                LastFaultAt = repairs.Where(work => work.AssetId == row.Id)
                    .Max(work => (DateTimeOffset?)work.CreatedAt),
                HasOpenFault = repairs.Any(work => work.AssetId == row.Id
                    && work.Status != WorkOrderStatus.Closed && work.Status != WorkOrderStatus.Cancelled),
                Stands = row.OperatingStatus == OperatingStatus.Down || row.OperatingStatus == OperatingStatus.Faulty
                    || row.OperatingStatus == OperatingStatus.InMaintenance,
            })
            .OrderByDescending(row => row.Stands).ThenByDescending(row => row.HasOpenFault).ThenBy(row => row.Code)
            .ThenBy(row => row.Id).Take(ShownAssets).ToListAsync(cancellationToken);
        return
        [
            .. found.Select(row => new AssetFault(
                row.Id, row.Code, row.Name, row.OperatingStatus, row.LastFaultAt,
                row.Stands ? AssetWarning.Alert : row.HasOpenFault ? AssetWarning.Watch : AssetWarning.None)),
        ];
    }

    /// <summary>Who asks, and for which site.</summary>
    private sealed record Reading(IReadOnlyCollection<AccessGrant> Grants, Guid UserId, WorkOrderFilter Filter);

    /// <summary>The records with the same state, person and department.</summary>
    private sealed record WorkCell(WorkOrderStatus Status, Guid? AssigneeId, Guid? DepartmentId, int Count);
}
