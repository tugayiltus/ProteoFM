using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// The reports about work and the people who do it. Every read of work goes through the one rule of the lists, so a report
/// never counts work that its reader could not open.
/// </summary>
public sealed class OperationsReports(
    ProteoDbContext context, WorkOrderReader works, WorkMeasures measures, WorkOrderReportService repairs,
    ScheduleReader schedule)
{
    /// <summary>What the schedule shows at most.</summary>
    internal const int LongestCapacity = 42;
    private const int PageSize = 100;
    internal const string Postponed = PostponedWork.Action;
    internal const string Held = "work_order.held";
    internal const string Assigned = "work_order.assigned";
    internal const string PermitStopped = "work_order.permit_stopped";
    internal const string PermitReturned = "work_permit.handed_back";

    internal static readonly string[] Assignments =
    [
        Assigned, "work_order.assigned_automatically", "work_order.claimed", "work_order.call_taken",
    ];

    /// <summary>Everything that ends a stop. A second hold ends the first one, because it names another reason.</summary>
    internal static readonly string[] Stops =
    [
        Held, Postponed, "work_order.resumed", "work_order.postponement_ended", "work_order.started", "work_order.submitted",
        "work_order.closed", "work_order.cancelled", "work_order.reopened", Assigned, PermitStopped,
    ];

    private const string Preventive = "preventive";

    internal async Task<List<ReportFact>> OpenedAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        var rows = await ReadAsync(
            Seen(question).Where(row => row.CreatedAt >= start && row.CreatedAt < until), cancellationToken);
        return rows.ConvertAll(row => FactOf(question, row, row.CreatedAt, 1, ReportKind.Of(row.Status)));
    }

    internal async Task<List<ReportFact>> CompletedAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        (await ReadAsync(Closed(question), cancellationToken))
            .ConvertAll(row => FactOf(question, row, row.ClosedAt, 1, TypeOf(row)));

    internal async Task<List<ReportFact>> LoadAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        (await ReadAsync(
            await measures.ApplyAsync(Seen(question), WorkMeasure.Open, null, cancellationToken), cancellationToken))
            .ConvertAll(row => FactOf(question, row, null, 1, ReportKind.Of(row.Status)));

    internal async Task<List<ReportFact>> LateAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        (await ReadAsync(
            await measures.ApplyAsync(Seen(question), WorkMeasure.Overdue, null, cancellationToken), cancellationToken))
            .ConvertAll(row => FactOf(question, row, null, 1, ReportKind.Of(row.Status)));

    /// <summary>Work that nobody has taken yet is a row without a value. It is not a wait of zero minutes.</summary>
    internal async Task<List<ReportFact>> FirstAssignmentAsync(
        ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        var rows = Seen(question).Where(row => row.CreatedAt >= start && row.CreatedAt < until);
        var found = await ReadAsync(rows, cancellationToken);
        var first = await context.AuditEvents
            .Where(one => one.SubjectType == WorkOrder.Subject && Assignments.Contains(one.Action)
                && rows.Any(row => row.Id == one.SubjectId))
            .GroupBy(one => one.SubjectId).Select(group => new { group.Key, At = group.Min(one => one.OccurredAt) })
            .ToDictionaryAsync(row => row.Key, row => row.At, cancellationToken);
        return found.ConvertAll(row => FactOf(
            question, row, row.CreatedAt,
            first.TryGetValue(row.Id, out var at) ? Minutes(at - row.CreatedAt) : null, ReportKind.Of(row.Status)));
    }

    internal Task<List<ReportFact>> ResponseAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        PromisesAsync(
            question, promise => promise.ResponseDueAt is null
                ? null
                : Minutes((promise.RespondedAt ?? promise.EndedAt!.Value) - promise.StartedAt),
            cancellationToken);

    internal Task<List<ReportFact>> ResolutionAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        PromisesAsync(
            question, promise => promise.ResolutionDueAt is { } due ? promise.EndedAt <= due ? 1 : 0 : null,
            cancellationToken);

    internal async Task<List<ReportFact>> EscalatedAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        var rows = await (
            from row in Seen(question)
            join escalation in context.Escalations on row.Id equals escalation.WorkOrderId
            where escalation.CreatedAt >= start && escalation.CreatedAt < until
            orderby escalation.Id
            select new
            {
                row.Id,
                row.Year,
                row.Sequence,
                row.Title,
                row.FacilityId,
                row.AssetId,
                row.TeamId,
                escalation.CreatedAt,
                escalation.Level,
                escalation.Reason,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, NameOf(row.Year, row.Sequence, row.Title), row.FacilityId,
            question.DayAt(row.FacilityId, row.CreatedAt), 1)
        {
            AssetId = row.AssetId,
            TeamId = row.TeamId,
            // One by hand has a reason that somebody wrote; one of the policy has only its level.
            Kind = row.Level is { } level
                ? new ReportKind("EscalationLevel", level.ToString(CultureInfo.InvariantCulture))
                : new ReportKind("EscalationReason", row.Reason),
        });
    }

    /// <summary>
    /// How long work stood still, by the day on which the stop began. A stop that goes on lasts until now.
    /// </summary>
    internal async Task<List<ReportFact>> StopsAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        var seen = Seen(question);
        var begun = context.AuditEvents.Where(one => one.SubjectType == WorkOrder.Subject
            && (one.Action == Held || one.Action == Postponed || one.Action == PermitStopped)
            && one.OccurredAt >= start && one.OccurredAt < until);
        var rows = await ReadAsync(seen.Where(row => begun.Any(one => one.SubjectId == row.Id)), cancellationToken);
        var ids = rows.Select(row => row.Id).ToArray();
        var steps = await context.AuditEvents
            .Where(one => one.SubjectType == WorkOrder.Subject && Stops.Contains(one.Action) && ids.Contains(one.SubjectId)
                && one.OccurredAt >= start)
            .OrderBy(one => one.OccurredAt).ThenBy(one => one.Id)
            .Select(one => new StopStep(one.SubjectId, one.Action, one.Details, one.OccurredAt))
            .ToListAsync(cancellationToken);
        steps.AddRange(await context.WorkPermits
            .Where(permit => ids.Contains(permit.WorkOrderId) && permit.HandedBackAt >= start)
            .Select(permit => new StopStep(permit.WorkOrderId, PermitReturned, "{}", permit.HandedBackAt!.Value))
            .ToListAsync(cancellationToken));
        var events = steps.ToLookup(one => one.WorkId);
        return
        [
            .. rows.SelectMany(row =>
            {
                var turns = TurnsOf(events[row.Id].OrderBy(step => step.At));
                return turns.Select((step, index) => (Step: step, End: turns.ElementAtOrDefault(index + 1)?.At))
                    .Where(one => one.Step.Action is Held or Postponed or PermitStopped)
                    .Select(one => FactOf(
                        question, row, one.Step.At, Hours((one.End ?? question.Now) - one.Step.At), KindOf(one.Step)));
            }),
        ];
    }

    /// <summary>
    /// The steps at which a stop begins or ends. Another team alone does not end one, and a site that is handed back ends only
    /// the stop that waited for a permit.
    /// </summary>
    private static List<StopStep> TurnsOf(IEnumerable<StopStep> steps)
    {
        var turns = new List<StopStep>();
        foreach (var step in steps)
        {
            var counts = step.Action switch
            {
                Assigned => AssignmentRecord.Read(step.Details) is not { FromId: null, ToId: null },
                PermitReturned => turns.LastOrDefault() is { } last && WaitsForPermit(last),
                _ => true,
            };
            if (counts)
            {
                turns.Add(step);
            }
        }

        return turns;
    }

    private static bool WaitsForPermit(StopStep step) =>
        step.Action is Held or PermitStopped && KindOf(step) == ReportKind.Of(HoldReason.Approval);

    private static ReportKind KindOf(StopStep step) => step.Action switch
    {
        Held => ReportKind.Of(ReasonOf(step.Details)),
        PermitStopped => ReportKind.Of(HoldReason.Approval),
        _ => ReportKind.Of(WorkOrderStatus.Postponed),
    };

    /// <summary>One row for each shift of a person: the reserved minutes against those of the shift.</summary>
    internal async Task<List<ReportFact>> CapacityAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var facts = new List<ReportFact>();
        foreach (var facilityId in question.Sites)
        {
            var filter = new CapacityFilter(
                facilityId, question.TeamId, From: question.From, Days: question.To.DayNumber - question.From.DayNumber + 1);
            Capacity found;
            var number = 1;
            do
            {
                found = await schedule.ReadCapacityAsync(
                    question.Active, question.Grants, filter, new PageRequest(number, PageSize), cancellationToken);
                facts.AddRange(found.Items.SelectMany(person => person.Shifts.Select(shift =>
                    new ReportFact(person.Id, person.Name, facilityId, shift.On, shift.BookedMinutes)
                    {
                        Denominator = shift.Minutes,
                        TeamId = question.TeamId,
                        Kind = new ReportKind($"Shift.{shift.ShiftId}", shift.ShiftName),
                    })));
                number++;
            }
            while ((number - 1) * PageSize < found.Total && facts.Count <= ReportLimits.MostRows);
        }

        return facts;
    }

    /// <summary>Only closed work with an estimate and with time that somebody recorded can be compared.</summary>
    internal async Task<List<ReportFact>> EstimateAsync(ReportQuestion question, CancellationToken cancellationToken) =>
    [
        .. (await ReadAsync(Closed(question).Where(row => row.EstimateMinutes != null), cancellationToken))
            .Select(row => FactOf(question, row, row.ClosedAt, row.Minutes - row.EstimateMinutes, TypeOf(row))),
    ];

    internal async Task<List<ReportFact>> PreventiveAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        return (await ReadAsync(
            Seen(question).Where(row => row.CreatedAt >= start && row.CreatedAt < until), cancellationToken))
            .ConvertAll(row => FactOf(
                question, row, row.CreatedAt, row.TypeKey == Preventive ? 1 : 0, TypeOf(row)));
    }

    /// <summary>The same rows and the same clock as the repair time of the report of the work orders.</summary>
    internal async Task<List<ReportFact>> RepairTimeAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        (await ReadAsync(
            repairs.Repairs(Closed(question)).Where(row => row.SubmittedAt != null), cancellationToken))
            .ConvertAll(row => FactOf(
                question, row, row.ClosedAt, Hours(row.SubmittedAt!.Value - (row.DecidedAt ?? row.CreatedAt)), TypeOf(row)));

    /// <summary>The promises of the service level that ended in the days, with the value that one of them gives.</summary>
    private async Task<List<ReportFact>> PromisesAsync(
        ReportQuestion question, Func<SlaPeriod, decimal?> valueOf, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        var rows = await (
            from row in Seen(question)
            join promise in context.SlaPeriods.AsNoTracking() on row.Id equals promise.WorkOrderId
            where promise.Outcome == SlaOutcome.Closed && promise.EndedAt >= start && promise.EndedAt < until
            orderby promise.Id
            select new
            {
                row.Id,
                row.Year,
                row.Sequence,
                row.Title,
                row.FacilityId,
                row.AssetId,
                row.TeamId,
                Promise = promise,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(row => (Row: row, Value: valueOf(row.Promise))).Where(one => one.Value is not null)
                .Select(one => new ReportFact(
                    one.Row.Id, NameOf(one.Row.Year, one.Row.Sequence, one.Row.Title), one.Row.FacilityId,
                    question.DayAt(one.Row.FacilityId, one.Row.Promise.EndedAt!.Value), one.Value)
                {
                    AssetId = one.Row.AssetId,
                    TeamId = one.Row.TeamId,
                    Kind = ReportKind.Of(one.Row.Promise.Priority),
                }),
        ];
    }

    /// <summary>The work of the sites that is or was work. A request that waits for a decision is not work yet.</summary>
    private IQueryable<WorkOrder> Seen(ReportQuestion question)
    {
        var (sites, teamId, assetId) = (question.Sites, question.TeamId, question.AssetId);
        return WorkMeasures.Worked(works.Visible(question.Grants, question.UserId)).AsNoTracking().Where(row =>
            row.Status != WorkOrderStatus.PendingApproval && sites.Contains(row.FacilityId)
            && (teamId == null || row.TeamId == teamId) && (assetId == null || row.AssetId == assetId));
    }

    private IQueryable<WorkOrder> Closed(ReportQuestion question)
    {
        var (start, until) = (question.Earliest, question.Latest);
        return Seen(question).Where(row =>
            row.Status == WorkOrderStatus.Closed && row.ClosedAt >= start && row.ClosedAt < until);
    }

    private async Task<List<Line>> ReadAsync(IQueryable<WorkOrder> rows, CancellationToken cancellationToken) =>
        await rows.OrderBy(row => row.Id).Take(ReportLimits.MostRows + 1).Select(row => new Line
        {
            Id = row.Id,
            Year = row.Year,
            Sequence = row.Sequence,
            Title = row.Title,
            FacilityId = row.FacilityId,
            AssetId = row.AssetId,
            TeamId = row.TeamId,
            Status = row.Status,
            CreatedAt = row.CreatedAt,
            DecidedAt = row.DecidedAt,
            SubmittedAt = row.SubmittedAt,
            ClosedAt = row.ClosedAt,
            EstimateMinutes = row.EstimateMinutes,
            Minutes = context.TimeEntries.Where(entry => entry.WorkOrderId == row.Id).Sum(entry => entry.Minutes),
            TypeId = row.WorkTypeId,
            TypeKey = context.WorkTypes.Where(type => type.Id == row.WorkTypeId).Select(type => type.Key).FirstOrDefault(),
            TypeName = context.WorkTypes.Where(type => type.Id == row.WorkTypeId).Select(type => type.Name).FirstOrDefault(),
        }).ToListAsync(cancellationToken);

    private static ReportFact FactOf(
        ReportQuestion question, Line row, DateTimeOffset? at, decimal? value, ReportKind kind) =>
        new(row.Id, NameOf(row.Year, row.Sequence, row.Title), row.FacilityId,
            at is { } time ? question.DayAt(row.FacilityId, time) : null, value)
        {
            AssetId = row.AssetId,
            TeamId = row.TeamId,
            Kind = kind,
        };

    private static ReportKind TypeOf(Line row) => row.TypeKey is { } key
        ? new ReportKind($"WorkType.{key}")
        : new ReportKind($"WorkType.{row.TypeId}", row.TypeName);

    /// <summary>The reason as the event of the hold names it.</summary>
    internal static HoldReason ReasonOf(string details)
    {
        using var document = JsonDocument.Parse(details);
        var reason = document.RootElement.EnumerateObject()
            .Where(field => field.NameEquals("reason") || field.NameEquals("Reason"))
            .Select(field => field.Value.ToString()).FirstOrDefault();
        return Enum.TryParse<HoldReason>(reason, ignoreCase: true, out var known) ? known : HoldReason.Other;
    }

    private static string NameOf(int year, int sequence, string title) =>
        string.Create(CultureInfo.InvariantCulture, $"{year}-{sequence:D5} {title}");

    private static decimal Minutes(TimeSpan time) => (decimal)time.TotalMinutes;

    private static decimal Hours(TimeSpan time) => (decimal)time.TotalHours;

    private sealed class Line
    {
        public required Guid Id { get; init; }

        public required int Year { get; init; }

        public required int Sequence { get; init; }

        public required string Title { get; init; }

        public required Guid FacilityId { get; init; }

        public Guid? AssetId { get; init; }

        public Guid? TeamId { get; init; }

        public required WorkOrderStatus Status { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? DecidedAt { get; init; }

        public DateTimeOffset? SubmittedAt { get; init; }

        public DateTimeOffset? ClosedAt { get; init; }

        public int? EstimateMinutes { get; init; }

        /// <summary>Null when nobody recorded any time.</summary>
        public int? Minutes { get; init; }

        public required Guid TypeId { get; init; }

        public string? TypeKey { get; init; }

        public string? TypeName { get; init; }
    }

    private sealed record StopStep(Guid WorkId, string Action, string Details, DateTimeOffset At);
}
