using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>From when to when a work was there. The end is its closing or its cancellation.</summary>
/// <param name="DueAt">The date that a planner has set, otherwise the target of the policy.</param>
/// <param name="StoppedAt">Since when the clock of the policy stands still.</param>
internal sealed record OperationLife(WorkOrder Work, DateTimeOffset? EndedAt, DateTimeOffset? DueAt, DateTimeOffset? StoppedAt)
{
    public bool IsClosed => Work.Status is WorkOrderStatus.Closed;

    public bool IsCancelled => Work.Status is WorkOrderStatus.Cancelled;

    /// <summary>Whether the work was there at some moment from the first one on and before the second one.</summary>
    public bool IsThere(DateTimeOffset start, DateTimeOffset end) =>
        Work.CreatedAt < end && (EndedAt is null || EndedAt >= start);

    /// <summary>Whether the work was open at a moment.</summary>
    public bool IsOpenAt(DateTimeOffset time) => Work.CreatedAt < time && (EndedAt is null || EndedAt >= time);

    public bool Ended(DateTimeOffset start, DateTimeOffset end) => EndedAt >= start && EndedAt < end;

    /// <summary>
    /// Whether the target had passed at a moment, or at the end of the work before it. A target that stands still is not
    /// missed.
    /// </summary>
    public bool IsLateAt(DateTimeOffset time)
    {
        var until = EndedAt < time ? EndedAt.Value : time;
        return DueAt < (EndedAt is null && StoppedAt < until ? StoppedAt.Value : until);
    }
}

/// <summary>The names that the rows of a view need.</summary>
internal sealed record OperationNames(
    IReadOnlyDictionary<Guid, WorkTypeReference> Types, IReadOnlyDictionary<Guid, string> Teams,
    IReadOnlyDictionary<Guid, string> Departments, StringComparer Order)
{
    public string? TeamOf(Guid? id) => id is { } known ? Teams.GetValueOrDefault(known) : null;

    public string? DepartmentOf(Guid? id) => id is { } known ? Departments.GetValueOrDefault(known) : null;

    /// <summary>What the kinds of work are put in order by.</summary>
    public string TypeOf(Guid id) => Types[id].Name ?? Types[id].Key ?? string.Empty;
}

/// <summary>
/// Reads the works of the operation views. Every view begins here, so all of them have the same filter and none shows a work
/// that its reader may not see.
/// </summary>
public sealed class OperationWorks(ProteoDbContext context, WorkOrderReportService reports, WorkMeasures measures)
{
    /// <summary>The works that were there on at least one day of the period, or what a measure counts in it.</summary>
    internal async Task<IQueryable<WorkOrder>> QueryAsync(
        OperationQuestion question, WorkMeasure? measure, CancellationToken cancellationToken)
    {
        var sites = question.SiteIds;
        return await EnteredAsync(
            question,
            (await reports.QueryAsync(question.Grants, question.UserId, question.FilterOf(measure), cancellationToken))
                .Where(row => sites.Contains(row.FacilityId)),
            cancellationToken);
    }

    /// <summary>
    /// Keeps the works that were entered in the hour and in the shift of the filter. Each site has its own clock and an hour
    /// can come twice in a day, so the moments are compared here and not in the database.
    /// </summary>
    private async Task<IQueryable<WorkOrder>> EnteredAsync(
        OperationQuestion question, IQueryable<WorkOrder> rows, CancellationToken cancellationToken)
    {
        var (hour, shiftId) = (question.Filter.Hour, question.Filter.ShiftId);
        if (hour is null && shiftId is null)
        {
            return rows;
        }

        var shift = await context.Shifts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == shiftId, cancellationToken);
        if (shift is not null)
        {
            rows = rows.Where(row => row.FacilityId == shift.FacilityId);
        }

        var found = (await rows.Select(row => new { row.Id, row.FacilityId, row.CreatedAt }).Take(ReportLimits.MostRows + 1)
            .ToListAsync(cancellationToken)).Whole();
        var ids = found.FindAll(row =>
        {
            var zone = question.Sites[row.FacilityId].Zone;
            return (hour is null || OperationHours.Of(row.CreatedAt, zone) == hour)
                && (shift is null || OperationHours.IsIn(shift, row.CreatedAt, zone));
        }).ConvertAll(row => row.Id);
        return context.WorkOrders.Where(row => ids.Contains(row.Id));
    }

    internal async Task<List<WorkOrder>> ReadAsync(
        OperationQuestion question, WorkMeasure? measure, CancellationToken cancellationToken) =>
        await ReadAsync(await QueryAsync(question, measure, cancellationToken), cancellationToken);

    internal static async Task<List<WorkOrder>> ReadAsync(IQueryable<WorkOrder> rows, CancellationToken cancellationToken) =>
        (await rows.OrderByDescending(row => row.Year).ThenByDescending(row => row.Sequence).Take(ReportLimits.MostRows + 1)
            .ToListAsync(cancellationToken)).Whole();

    internal async Task<List<OperationLife>> ReadLivesAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var works = await ReadAsync(question, null, cancellationToken);
        var ids = works.ConvertAll(row => row.Id);
        var cancelled = await measures.Cancellations().Where(row => ids.Contains(row.SubjectId))
            .GroupBy(row => row.SubjectId).Select(group => new { group.Key, At = group.Max(row => row.OccurredAt) })
            .ToDictionaryAsync(group => group.Key, group => group.At, cancellationToken);
        var due = await measures.WithDue(context.WorkOrders.Where(row => ids.Contains(row.Id)))
            .Select(row => new { row.Work.Id, row.DueAt, row.StoppedAt }).ToDictionaryAsync(row => row.Id, cancellationToken);
        return works.ConvertAll(row => new OperationLife(
            row,
            row.Status switch
            {
                WorkOrderStatus.Closed => row.ClosedAt,
                WorkOrderStatus.Cancelled => cancelled.TryGetValue(row.Id, out var at) ? at : null,
                _ => null,
            },
            due[row.Id].DueAt, due[row.Id].StoppedAt));
    }

    /// <summary>
    /// The requests that were entered in the period. One that still waits for its approval is no work yet, but it was asked for
    /// all the same.
    /// </summary>
    internal async Task<List<WorkOrder>> ReadRequestsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var decided = await ReadAsync(
            (await QueryAsync(question, null, cancellationToken)).Where(row => row.IsRequest), cancellationToken);
        var waiting = await ReadAsync(question, WorkMeasure.WaitingForApproval, cancellationToken);
        return [.. decided.Concat(waiting).DistinctBy(row => row.Id).Where(row => IsEntered(question, row))];
    }

    internal static bool IsEntered(OperationQuestion question, WorkOrder row) =>
        row.CreatedAt >= question.Sites[row.FacilityId].Start && row.CreatedAt < question.Sites[row.FacilityId].End;

    /// <summary>The finished entries of the work itself. The way, the preparation and the documents are not net time.</summary>
    internal async Task<ILookup<Guid, OperationSpan>> ReadSpansAsync(
        IReadOnlyCollection<WorkOrder> works, CancellationToken cancellationToken)
    {
        var ids = works.Select(row => row.Id).ToList();
        return (await context.TimeEntries
            .Where(row => ids.Contains(row.WorkOrderId) && row.Activity == TimeActivity.Work && row.Minutes != null
                && row.EndedAt != null)
            .Select(row => new { row.WorkOrderId, row.UserId, row.StartedAt, EndedAt = row.EndedAt!.Value, Minutes = row.Minutes!.Value })
            .ToListAsync(cancellationToken))
            .ToLookup(
                row => row.WorkOrderId,
                row => new OperationSpan(row.WorkOrderId, row.UserId, row.StartedAt, row.EndedAt, row.Minutes));
    }

    internal Task<OperationNames> ReadNamesAsync(
        OperationQuestion question, IReadOnlyCollection<WorkOrder> works, CancellationToken cancellationToken) =>
        ReadNamesAsync(
            question, works.Select(row => row.WorkTypeId), works.Select(row => row.TeamId),
            works.Select(row => row.DepartmentId), cancellationToken);

    internal async Task<OperationNames> ReadNamesAsync(
        OperationQuestion question, IEnumerable<Guid> typeIds, IEnumerable<Guid?> teamIds, IEnumerable<Guid?> departmentIds,
        CancellationToken cancellationToken)
    {
        var types = typeIds.Distinct().ToList();
        var teams = teamIds.OfType<Guid>().Distinct().ToList();
        var departments = departmentIds.OfType<Guid>().Distinct().ToList();
        return new OperationNames(
            await context.WorkTypes.Where(row => types.Contains(row.Id))
                .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name))
                .ToDictionaryAsync(row => row.Id, cancellationToken),
            await context.Teams.Where(row => teams.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken),
            await context.Departments.Where(row => departments.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken),
            question.Names);
    }
}

/// <summary>Decides whether a time may be shown to somebody who may not see persons.</summary>
internal static class OperationPrivacy
{
    /// <summary>With fewer people the time of a group tells how long one of them worked.</summary>
    public const int FewestPersons = 3;

    /// <returns>Null when the time may be shown. People at sites where the reader sees persons do not count.</returns>
    public static OperationGap? Judge(
        OperationQuestion question, IEnumerable<WorkOrder> works, ILookup<Guid, OperationSpan> spans)
    {
        var hidden = works.Where(work => !question.Sites[work.FacilityId].ShowsPersons)
            .SelectMany(work => spans[work.Id]).Select(span => span.UserId);
        return Judge(hidden);
    }

    /// <param name="hidden">The people whom the reader may not see, as often as they appear.</param>
    public static OperationGap? Judge(IEnumerable<Guid> hidden) =>
        hidden.Distinct().Count() is > 0 and < FewestPersons ? OperationGap.FewPersons : null;
}
