using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>The views about dates: planned maintenance that waits, and work that was put off.</summary>
public sealed class OperationPlanViews(
    ProteoDbContext context, OperationWorks works, MaintenanceCalendar calendar, PersonDirectory people)
{
    private static readonly MaintenanceStatus[] Waiting =
        [MaintenanceStatus.Coming, MaintenanceStatus.Late, MaintenanceStatus.Missed];

    /// <summary>The periods that nobody has finished. One can have no work yet, so their number opens no list of works.</summary>
    internal async Task<OperationSheet> WaitingAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var found = (await calendar.ReadAssignedAsync(
                new AccessScope(question.SiteIds), question.UserId, question.Period.From!.Value, question.Period.To!.Value,
                cancellationToken))
            .FindAll(row => Waiting.Contains(row.Item.Status) && Fits(question, row)
                && question.Sites.TryGetValue(row.Item.FacilityId, out var site)
                && row.Item.DueAt >= site.Start && row.Item.DueAt < site.End)
            .Whole();
        var names = await ReadNamesAsync(question, found, cancellationToken);
        var persons = (await people.ReadAsync(
                [.. found.Select(row => row.AssigneeId).OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);

        OperationFigure PersonOf(AssignedPeriod row) => question.Sites[row.FacilityId].ShowsPersons
            ? OperationFigure.Of(row.AssigneeId is { } id ? persons.GetValueOrDefault(id) : null)
            : OperationFigure.Missing(OperationGap.NoRight);

        return new OperationSheet(
            found.ConvertAll(row => new OperationLine(
                $"{row.Item.PlanId}|{row.Item.PeriodOn:O}",
                new Dictionary<OperationColumnId, OperationFigure>
                {
                    [OperationColumnId.Title] = OperationFigure.Of(row.Item.Title),
                    [OperationColumnId.Asset] = OperationFigure.Of(row.Item.Asset.Name),
                    [OperationColumnId.Site] = OperationFigure.Of(question.Sites[row.Item.FacilityId].Name),
                    [OperationColumnId.MaintenanceStatus] = OperationFigure.Of(row.Item.Status),
                    [OperationColumnId.FirstDueAt] = OperationFigure.Of(row.Item.FirstDueAt),
                    [OperationColumnId.DueAt] = OperationFigure.Of(row.Item.DueAt),
                    [OperationColumnId.Department] = OperationFigure.Of(names.DepartmentOf(row.DepartmentId)),
                    [OperationColumnId.Team] = OperationFigure.Of(names.TeamOf(row.TeamId)),
                    [OperationColumnId.Person] = PersonOf(row),
                    [OperationColumnId.Number] = OperationFigure.Of(row.Item.WorkOrderNumber),
                    [OperationColumnId.Periods] = OperationFigure.Number(1),
                })
            {
                TimeZone = question.Sites[row.Item.FacilityId].Zone.Id,
                WorkOrderId = row.Item.WorkOrderId,
            }),
            new OperationLine(
                string.Empty,
                new Dictionary<OperationColumnId, OperationFigure>
                {
                    [OperationColumnId.Periods] = OperationFigure.Number(found.Count),
                }));
    }

    /// <summary>
    /// Each time that a date was put off in the period, so one work can have more rows than one. A planner enters a reason
    /// only for the period of a plan.
    /// </summary>
    internal async Task<OperationSheet> PostponedAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        List<Change> found = [.. await ReadMovesAsync(question, cancellationToken), .. await ReadStopsAsync(question, cancellationToken)];
        var names = await works.ReadNamesAsync(
            question, found.Select(row => row.WorkTypeId), found.Select(row => row.TeamId),
            found.Select(row => row.DepartmentId), cancellationToken);
        return new OperationSheet(
            found.OrderByDescending(row => row.At).ThenBy(row => row.Id).ToList().Whole().ConvertAll(row => new OperationLine(
                row.Id.ToString(),
                new Dictionary<OperationColumnId, OperationFigure>
                {
                    [OperationColumnId.Number] = OperationFigure.Of(row.Number),
                    [OperationColumnId.Title] = OperationFigure.Of(row.Title),
                    [OperationColumnId.Site] = OperationFigure.Of(question.Sites[row.FacilityId].Name),
                    [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[row.WorkTypeId]),
                    [OperationColumnId.ChangedAt] = OperationFigure.Of(row.At),
                    [OperationColumnId.PreviousDueAt] = row switch
                    {
                        { Until: null } => OperationFigure.Missing(OperationGap.NotKept),
                        { DueAt: null } => OperationFigure.Missing(OperationGap.NoTarget),
                        _ => OperationFigure.Of(row.DueAt),
                    },
                    [OperationColumnId.DueAt] = row.Until is null
                        ? OperationFigure.Missing(OperationGap.NotKept)
                        : OperationFigure.Of(row.Until),
                    [OperationColumnId.MovedMinutes] = OperationFigure.Number(
                        row.Until - row.DueAt is { } time ? Math.Round((decimal)time.TotalMinutes) : null,
                        row.Until is null ? OperationGap.NotKept : OperationGap.NoTarget),
                    [OperationColumnId.Reason] = row.Reason is null
                        ? OperationFigure.Missing(OperationGap.NotKept)
                        : OperationFigure.Of(row.Reason),
                    [OperationColumnId.Department] = OperationFigure.Of(names.DepartmentOf(row.DepartmentId)),
                    [OperationColumnId.Team] = OperationFigure.Of(names.TeamOf(row.TeamId)),
                    [OperationColumnId.Works] = OperationFigure.Count(row.WorkOrderId is { } id ? [id] : []),
                })
            {
                TimeZone = question.Sites[row.FacilityId].Zone.Id,
                WorkOrderId = row.WorkOrderId,
            }),
            new OperationLine(
                string.Empty,
                new Dictionary<OperationColumnId, OperationFigure>
                {
                    [OperationColumnId.Works] = OperationFigure.Count(found.Select(row => row.WorkOrderId).OfType<Guid>()),
                }));
    }

    private async Task<List<Change>> ReadMovesAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        if (question.Sites.Count == 0)
        {
            return [];
        }

        var moves = (await calendar.ReadMovesAsync(
            new AccessScope(question.SiteIds), question.UserId, question.Sites.Values.Min(site => site.Start),
            question.Sites.Values.Max(site => site.End), ReportLimits.MostRows + 1, cancellationToken)).Whole();
        var ids = moves.Select(row => row.Period.Item.WorkOrderId).OfType<Guid>().Distinct().ToList();
        var states = await context.WorkOrders.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Status, cancellationToken);
        return
        [
            .. moves.Where(row => question.Sites.TryGetValue(row.Period.Item.FacilityId, out var site)
                    && row.Move.MovedAt >= site.Start && row.Move.MovedAt < site.End && Fits(question, row.Period)
                    && (question.Filter.Status is not { } status
                        || (row.Period.Item.WorkOrderId is { } id && states[id] == status)))
                .Select(row => new Change(
                    row.Move.Id, row.Move.MovedAt, row.Period.Item.WorkOrderId, row.Period.Item.WorkOrderNumber,
                    row.Period.Item.Title, row.Period.Item.FacilityId, row.Period.WorkTypeId, row.Period.DepartmentId,
                    row.Period.TeamId, row.Move.FromDueAt, row.Move.ToDueAt, row.Move.Reason)),
        ];
    }

    private async Task<List<Change>> ReadStopsAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        if (question.Sites.Count == 0)
        {
            return [];
        }

        // The limit counts only what can belong to the period. Each site has its own midnight, so the exact check follows.
        var start = question.Sites.Values.Min(site => site.Start);
        var end = question.Sites.Values.Max(site => site.End);
        var seen = await works.QueryAsync(question, null, cancellationToken);
        var stops = await (
            from stop in context.AuditEvents
            join work in seen on stop.SubjectId equals work.Id
            where stop.SubjectType == WorkOrder.Subject && stop.Action == PostponedWork.Action
                && stop.OccurredAt >= start && stop.OccurredAt < end
            orderby stop.OccurredAt descending, stop.Id
            select new { stop.Id, stop.OccurredAt, stop.Details, Work = work })
            .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return
        [
            .. stops.Whole().Where(row => row.OccurredAt >= question.Sites[row.Work.FacilityId].Start
                    && row.OccurredAt < question.Sites[row.Work.FacilityId].End)
                .Select(row =>
                {
                    var kept = JsonSerializer.Deserialize<PostponedWork>(row.Details, JsonSerializerOptions.Web);
                    return new Change(
                        row.Id, row.OccurredAt, row.Work.Id, row.Work.Number, row.Work.Title, row.Work.FacilityId,
                        row.Work.WorkTypeId, row.Work.DepartmentId, row.Work.TeamId, kept?.DueAt, kept?.Until, null);
                }),
        ];
    }

    private Task<OperationNames> ReadNamesAsync(
        OperationQuestion question, List<AssignedPeriod> rows, CancellationToken cancellationToken) =>
        works.ReadNamesAsync(
            question, rows.Select(row => row.WorkTypeId), rows.Select(row => row.TeamId),
            rows.Select(row => row.DepartmentId), cancellationToken);

    private static bool Fits(OperationQuestion question, AssignedPeriod row) =>
        (question.Filter.WorkTypeId is null || row.WorkTypeId == question.Filter.WorkTypeId)
        && (question.Filter.TeamId is null || row.TeamId == question.Filter.TeamId)
        && (question.Filter.DepartmentId is null || row.DepartmentId == question.Filter.DepartmentId);

    /// <param name="DueAt">The target before the change.</param>
    /// <param name="Until">The target after it. Empty when the history does not know it.</param>
    private sealed record Change(
        Guid Id, DateTimeOffset At, Guid? WorkOrderId, string? Number, string Title, Guid FacilityId, Guid WorkTypeId,
        Guid? DepartmentId, Guid? TeamId, DateTimeOffset? DueAt, DateTimeOffset? Until, string? Reason);
}
