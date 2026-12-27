using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// The average time from the beginning of corrective and emergency work to its delivery, for work that was closed.
/// </summary>
/// <param name="AverageHours">Empty when there is no such work.</param>
/// <param name="Count">How many pieces of work the average comes from.</param>
public sealed record RepairTime(double? AverageHours, int Count);

/// <summary>How many targets were kept among those that ended by closing. No eligible target means no data.</summary>
public sealed record SlaAttainment(int ResponseMet, int ResponseEligible, int ResolutionMet, int ResolutionEligible);

/// <param name="Total">Every record once, whatever other figures count it too.</param>
/// <param name="WorkMinutes">The time that was entered for the work and began in the period.</param>
public sealed record WorkOrderReportTotals(
    int Total, int Open, int Overdue, int Completed, int Cancelled, int WorkMinutes, SlaAttainment Sla,
    RepairTime RepairTime);

/// <param name="Id">The team or the membership, or empty for work without one.</param>
public sealed record WorkOrderReportGroup(Guid? Id, string? Name, int Total, int Overdue, int Completed);

/// <param name="QueueName">The team or the department that holds the work.</param>
/// <param name="TimeZone">The time zone of the facility, in which the dates are shown.</param>
/// <param name="DueAt">The date that a planner has set, otherwise the target of the policy.</param>
/// <param name="WorkMinutes">The time that was entered and began in the period.</param>
public sealed record WorkOrderReportRow(
    Guid Id, string Number, WorkOrderStatus Status, WorkPriority Priority, WorkTypeReference WorkType, string Title,
    string FacilityName, string? QueueName, string? AssigneeName, string TimeZone, DateTimeOffset CreatedAt,
    DateTimeOffset? DueAt, DateTimeOffset? SubmittedAt, DateTimeOffset? ClosedAt, DateTimeOffset? CancelledAt,
    int WorkMinutes);

/// <param name="AsOf">When the figures were read. Open and overdue work is counted as it was then.</param>
/// <param name="Rows">One page of the records behind the total.</param>
public sealed record WorkOrderReport(
    DateTimeOffset AsOf, WorkOrderReportTotals Totals, IReadOnlyList<WorkOrderReportGroup> ByTeam,
    IReadOnlyList<WorkOrderReportGroup> ByPerson, Page<WorkOrderReportRow> Rows);

/// <summary>Counts the work of the facilities for which a person may read reports.</summary>
public sealed class WorkOrderReportService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, WorkMeasures measures,
    PersonDirectory people, TimeProvider clock)
{
    private static readonly string[] RepairKeys = ["corrective", "emergency"];

    public Task<WorkOrderReport> ReadAsync(
        ActiveSession active, WorkOrderFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = await QueryAsync(grants, active.UserId, filter, token);
            var overdue = await measures.ApplyAsync(rows, WorkMeasure.Overdue, null, token);
            var completed = await measures.ApplyAsync(rows, WorkMeasure.Completed, filter.Period, token);
            var total = await rows.CountAsync(token);
            var totals = new WorkOrderReportTotals(
                total,
                await (await measures.ApplyAsync(rows, WorkMeasure.Open, null, token)).CountAsync(token),
                await overdue.CountAsync(token), await completed.CountAsync(token),
                await (await measures.ApplyAsync(rows, WorkMeasure.Cancelled, filter.Period, token)).CountAsync(token),
                await (await EntriesAsync(rows, filter.Period, token)).SumAsync(row => row.Minutes, token),
                await ReadAttainmentAsync(rows, filter.Period, token), await AverageAsync(completed, token));

            var teams = await GroupAsync(rows, overdue, completed, row => row.TeamId, token);
            var teamIds = teams.Select(group => group.Id).ToArray();
            var teamNames = await context.Teams.Where(row => teamIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, token);
            var persons = await GroupAsync(rows, overdue, completed, row => row.AssigneeId, token);
            var personNames = (await people.ReadAsync(
                    [.. persons.Select(group => group.Id).OfType<Guid>()], token))
                .ToDictionary(person => person.Id, person => person.Name);
            return new WorkOrderReport(
                clock.GetUtcNow(), totals, Named(teams, teamNames, active.Language),
                Named(persons, personNames, active.Language),
                new Page<WorkOrderReportRow>(
                    await ReadRowsAsync(rows, filter.Period, page.Offset, page.Size, token), total));
        }, cancellationToken);
    }

    /// <summary>The records of a report. Needs the right for reports besides the right to see the work.</summary>
    internal async Task<IQueryable<WorkOrder>> QueryAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ViewReports)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        var rows = WorkMeasures.Worked(await works.QueryAsync(grants, userId, filter, cancellationToken));
        return scope.FacilityIds is { } ids ? rows.Where(row => ids.Contains(row.FacilityId)) : rows;
    }

    internal async Task<IReadOnlyList<WorkOrderReportRow>> ReadRowsAsync(
        IQueryable<WorkOrder> rows, WorkPeriod? period, int offset, int count, CancellationToken cancellationToken)
    {
        var found = await rows.OrderByDescending(row => row.Year).ThenByDescending(row => row.Sequence)
            .Skip(offset).Take(count).ToListAsync(cancellationToken);
        var ids = found.Select(row => row.Id).ToArray();
        var items = (await works.ToItemsAsync(found, cancellationToken)).ToDictionary(row => row.Id);
        var typeIds = found.Select(row => row.WorkTypeId).Distinct().ToArray();
        var types = await context.WorkTypes.Where(row => typeIds.Contains(row.Id))
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var facilities = await context.Facilities.ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var cancelled = await measures.Cancellations().Where(row => ids.Contains(row.SubjectId))
            .GroupBy(row => row.SubjectId)
            .Select(group => new { group.Key, At = group.Max(row => row.OccurredAt) })
            .ToDictionaryAsync(group => group.Key, group => group.At, cancellationToken);
        var minutes = await (await EntriesAsync(
                context.WorkOrders.Where(row => ids.Contains(row.Id)), period, cancellationToken))
            .GroupBy(row => row.WorkOrderId)
            .Select(group => new { group.Key, Minutes = group.Sum(row => row.Minutes) })
            .ToDictionaryAsync(group => group.Key, group => group.Minutes, cancellationToken);
        return
        [
            .. found.Select(row => new WorkOrderReportRow(
                row.Id, row.Number, row.Status, row.Priority, types[row.WorkTypeId], row.Title,
                facilities[row.FacilityId], items[row.Id].QueueName, items[row.Id].AssigneeName,
                items[row.Id].TimeZone, row.CreatedAt, items[row.Id].DueAt, row.SubmittedAt, row.ClosedAt,
                cancelled.TryGetValue(row.Id, out var at) ? at : null, minutes.GetValueOrDefault(row.Id))),
        ];
    }

    internal async Task<RepairTime> ReadRepairTimeAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, WorkOrderFilter filter, CancellationToken cancellationToken) =>
        await AverageAsync(
            await QueryAsync(grants, userId, filter with { Measure = WorkMeasure.Completed }, cancellationToken),
            cancellationToken);

    /// <summary>
    /// Compares the repairs with the first promise for the same work. Without one there is nothing to reach.
    /// </summary>
    internal async Task<RepairTarget> ReadRepairTargetAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        var completed = await QueryAsync(
            grants, userId, filter with { Measure = WorkMeasure.Completed }, cancellationToken);
        var rows = from row in Repairs(completed)
                   join promise in context.SlaPeriods on row.Id equals promise.WorkOrderId
                   where row.SubmittedAt != null && !promise.IsReopened && promise.ResolutionDueAt != null
                   select new
                   {
                       Actual = (row.SubmittedAt!.Value - (row.DecidedAt ?? row.CreatedAt)).TotalHours,
                       Target = (promise.ResolutionDueAt!.Value - promise.StartedAt).TotalHours,
                   };
        var actual = await rows.AverageAsync(row => (double?)row.Actual, cancellationToken);
        var target = await rows.AverageAsync(row => (double?)row.Target, cancellationToken);
        return new RepairTarget(
            actual, target, await rows.CountAsync(cancellationToken),
            actual is null || target is null ? RepairTargetState.NoData
            : actual <= target ? RepairTargetState.Reached : RepairTargetState.Missed);
    }

    /// <summary>The work that repairs a fault.</summary>
    internal IQueryable<WorkOrder> Repairs(IQueryable<WorkOrder> rows) => rows.Where(row =>
        context.WorkTypes.Any(type => type.Id == row.WorkTypeId && RepairKeys.Contains(type.Key)));

    /// <summary>A request begins to be work with its approval, everything else when it is entered.</summary>
    private async Task<RepairTime> AverageAsync(IQueryable<WorkOrder> completed, CancellationToken cancellationToken)
    {
        var repairs = Repairs(completed).Where(row => row.SubmittedAt != null)
            .Select(row => (row.SubmittedAt!.Value - (row.DecidedAt ?? row.CreatedAt)).TotalHours);
        return new RepairTime(
            await repairs.AverageAsync(hours => (double?)hours, cancellationToken),
            await repairs.CountAsync(cancellationToken));
    }

    private async Task<SlaAttainment> ReadAttainmentAsync(
        IQueryable<WorkOrder> rows, WorkPeriod? period, CancellationToken cancellationToken)
    {
        var windows = await measures.WindowsAsync(period ?? WorkPeriod.Always, cancellationToken);
        var ended = from row in rows
                    join window in windows on row.FacilityId equals window.FacilityId
                    join promise in context.SlaPeriods on row.Id equals promise.WorkOrderId
                    where promise.Outcome == SlaOutcome.Closed && promise.EndedAt >= window.StartAt
                        && promise.EndedAt < window.EndAt
                    select promise;
        return new SlaAttainment(
            await ended.CountAsync(
                row => (row.RespondedAt ?? row.EndedAt) <= row.ResponseDueAt, cancellationToken),
            await ended.CountAsync(row => row.ResponseDueAt != null, cancellationToken),
            await ended.CountAsync(row => row.EndedAt <= row.ResolutionDueAt, cancellationToken),
            await ended.CountAsync(row => row.ResolutionDueAt != null, cancellationToken));
    }

    private async Task<IQueryable<Effort>> EntriesAsync(
        IQueryable<WorkOrder> rows, WorkPeriod? period, CancellationToken cancellationToken)
    {
        var windows = await measures.WindowsAsync(period ?? WorkPeriod.Always, cancellationToken);
        return from row in rows
               join window in windows on row.FacilityId equals window.FacilityId
               join entry in context.TimeEntries on row.Id equals entry.WorkOrderId
               where entry.Minutes != null && entry.StartedAt >= window.StartAt && entry.StartedAt < window.EndAt
               select new Effort { WorkOrderId = row.Id, Minutes = entry.Minutes!.Value };
    }

    private static async Task<List<WorkOrderReportGroup>> GroupAsync(
        IQueryable<WorkOrder> rows, IQueryable<WorkOrder> overdue, IQueryable<WorkOrder> completed,
        Expression<Func<WorkOrder, Guid?>> key, CancellationToken cancellationToken)
    {
        Task<List<KeyCount>> CountAsync(IQueryable<WorkOrder> part) => part.GroupBy(key)
            .Select(group => new KeyCount { Id = group.Key, Count = group.Count() }).ToListAsync(cancellationToken);
        var all = await CountAsync(rows);
        var late = (await CountAsync(overdue)).ToLookup(group => group.Id, group => group.Count);
        var done = (await CountAsync(completed)).ToLookup(group => group.Id, group => group.Count);
        return
        [
            .. all.Select(group => new WorkOrderReportGroup(
                group.Id, null, group.Count, late[group.Id].SingleOrDefault(), done[group.Id].SingleOrDefault())),
        ];
    }

    private static IReadOnlyList<WorkOrderReportGroup> Named(
        List<WorkOrderReportGroup> groups, Dictionary<Guid, string> names, string language) =>
    [
        .. groups.Select(group => group with { Name = group.Id is { } id ? names.GetValueOrDefault(id) : null })
            .OrderByDescending(group => group.Total).ThenBy(
                group => group.Name, StringComparer.Create(CultureInfo.GetCultureInfo(language), ignoreCase: false)),
    ];

    private sealed class KeyCount
    {
        public Guid? Id { get; init; }

        public int Count { get; init; }
    }

    private sealed class Effort
    {
        public required Guid WorkOrderId { get; init; }

        public required int Minutes { get; init; }
    }
}
