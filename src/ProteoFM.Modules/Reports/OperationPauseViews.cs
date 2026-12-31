using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>The works that stand still now, and how long they have waited (ADR-0078).</summary>
public sealed class OperationPauseViews(ProteoDbContext context, OperationWorks works, PersonDirectory people)
{
    private const string Viewed = "work_order.viewed";
    private const string OfVendor = "work_order.vendor_";

    private static readonly string[] Steps = [.. OperationsReports.Stops, .. OperationsReports.Assignments];

    /// <summary>
    /// Every work on hold, the longest pause first. The clock of the service level can stand still, this one never does. A work
    /// that goes on is not here any more, but its waiting stays in the sum when it is paused again.
    /// </summary>
    internal async Task<OperationSheet> PausedAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var lives = (await works.ReadLivesAsync(question, cancellationToken))
            .FindAll(life => life.Work.Status == WorkOrderStatus.OnHold);
        var found = lives.ConvertAll(life => life.Work);
        var ids = found.ConvertAll(row => row.Id);
        var names = await works.ReadNamesAsync(question, found, cancellationToken);
        var pauses = await ReadPausesAsync(ids, question.Now, cancellationToken);
        var last = await ReadLastAsync(ids, cancellationToken);
        var persons = (await people.ReadAsync(
            [
                .. found.Where(row => question.Sites[row.FacilityId].ShowsPersons).Select(row => row.AssigneeId)
                    .OfType<Guid>().Distinct(),
            ], cancellationToken)).ToDictionary(person => person.Id, person => person.Name);

        OperationLine LineOf(OperationLife life)
        {
            var (work, site) = (life.Work, question.Sites[life.Work.FacilityId]);
            var pause = pauses[work.Id];
            var step = last.GetValueOrDefault(work.Id);
            return OperationWorkViews.LineOf(question, work, new()
            {
                [OperationColumnId.Works] = OperationFigure.Count([work.Id]),
                [OperationColumnId.Number] = OperationFigure.Of(work.Number),
                [OperationColumnId.Title] = OperationFigure.Of(work.Title),
                [OperationColumnId.Site] = OperationFigure.Of(site.Name),
                [OperationColumnId.WorkType] = OperationFigure.Of(names.Types[work.WorkTypeId]),
                [OperationColumnId.Priority] = OperationFigure.Of(work.Priority),
                [OperationColumnId.HoldReason] = OperationFigure.Of(TermOf(work.HoldReason ?? HoldReason.Other)),
                [OperationColumnId.Reason] = OperationFigure.Of(work.HoldNote),
                [OperationColumnId.PausedAt] = pause.Since is null
                    ? OperationFigure.Missing(OperationGap.NotKept)
                    : OperationFigure.Of(pause.Since),
                [OperationColumnId.PausedMinutes] = OperationFigure.Number(
                    pause.Since is { } since ? Minutes(question.Now - since) : null, OperationGap.NotKept),
                [OperationColumnId.TotalWaitingMinutes] = OperationFigure.Number(
                    pause.Since is null ? null : Minutes(pause.Total), OperationGap.NotKept),
                [OperationColumnId.LastAction] = step is null
                    ? OperationFigure.Missing(OperationGap.NotKept)
                    : OperationFigure.Of(ActionOf(step.Action, site.ShowsVendors)),
                [OperationColumnId.LastActionAt] = OperationFigure.Of(step?.At),
                [OperationColumnId.Team] = OperationFigure.Of(names.TeamOf(work.TeamId)),
                [OperationColumnId.Person] = site.ShowsPersons
                    ? OperationFigure.Of(work.AssigneeId is { } id ? persons.GetValueOrDefault(id) : null)
                    : OperationFigure.Missing(OperationGap.NoRight),
                [OperationColumnId.DueAt] = life.DueAt is null
                    ? OperationFigure.Missing(OperationGap.NoTarget)
                    : OperationFigure.Of(life.DueAt),
            });
        }

        return new OperationSheet(
            [
                .. lives.OrderBy(life => pauses[life.Work.Id].Since ?? DateTimeOffset.MinValue)
                    .ThenBy(life => life.Work.Id).Select(LineOf),
            ],
            new OperationLine(string.Empty, new Dictionary<OperationColumnId, OperationFigure>
            {
                [OperationColumnId.Works] = OperationFigure.Count(ids),
                [OperationColumnId.TotalWaitingMinutes] = OperationFigure.Number(
                    pauses.Values.Sum(pause => Minutes(pause.Total))),
            }));
    }

    /// <summary>
    /// Follows the steps of each work. A pause ends with the next step that moves the work, also when somebody else gets it.
    /// Another team alone does not end it. A pause for a permit ends when the permit comes back too.
    /// </summary>
    private async Task<Dictionary<Guid, Pause>> ReadPausesAsync(
        List<Guid> ids, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var steps = await context.AuditEvents
            .Where(one => one.SubjectType == WorkOrder.Subject && ids.Contains(one.SubjectId) && Steps.Contains(one.Action))
            .OrderBy(one => one.OccurredAt).ThenBy(one => one.Id)
            .Select(one => new Step(one.SubjectId, one.Action, one.OccurredAt, one.Details)).ToListAsync(cancellationToken);
        steps.AddRange(await context.WorkPermits
            .Where(row => ids.Contains(row.WorkOrderId) && row.HandedBackAt != null)
            .Select(row => new Step(row.WorkOrderId, OperationsReports.PermitReturned, row.HandedBackAt!.Value, "{}"))
            .ToListAsync(cancellationToken));
        var all = steps.ToLookup(step => step.WorkId);
        return ids.ToDictionary(id => id, id => PauseOf(all[id].OrderBy(step => step.At), now));
    }

    private static Pause PauseOf(IEnumerable<Step> steps, DateTimeOffset now)
    {
        Step? open = null;
        var total = TimeSpan.Zero;
        foreach (var step in steps)
        {
            if ((step.Action is OperationsReports.PermitReturned && (open is null || !WaitsForPermit(open)))
                || (step.Action is OperationsReports.Assigned
                    && AssignmentRecord.Read(step.Details) is { FromId: null, ToId: null }))
            {
                continue;
            }

            total += open is null ? TimeSpan.Zero : step.At - open.At;
            open = step.Action is OperationsReports.Held or OperationsReports.Postponed or OperationsReports.PermitStopped
                ? step
                : null;
        }

        return new Pause(open?.At, total + (open is null ? TimeSpan.Zero : now - open.At));
    }

    private static bool WaitsForPermit(Step step) => step.Action is OperationsReports.PermitStopped
        || (step.Action is OperationsReports.Held && OperationsReports.ReasonOf(step.Details) is HoldReason.Approval);

    /// <summary>What was done last. Opening the work is no action.</summary>
    private async Task<Dictionary<Guid, Step>> ReadLastAsync(List<Guid> ids, CancellationToken cancellationToken) =>
        (await context.WorkOrders.AsNoTracking().Where(work => ids.Contains(work.Id))
            .Select(work => context.AuditEvents
                .Where(one => one.SubjectType == WorkOrder.Subject && one.SubjectId == work.Id && one.Action != Viewed)
                .OrderByDescending(one => one.OccurredAt).ThenByDescending(one => one.Id).FirstOrDefault())
            .ToListAsync(cancellationToken))
        .OfType<AuditEvent>()
        .ToDictionary(one => one.SubjectId, one => new Step(one.SubjectId, one.Action, one.OccurredAt, one.Details));

    private static OperationTerm TermOf(HoldReason reason) => reason switch
    {
        HoldReason.Parts => OperationTerm.HeldForParts,
        HoldReason.Access => OperationTerm.HeldForAccess,
        HoldReason.Vendor => OperationTerm.HeldForVendor,
        HoldReason.Approval => OperationTerm.HeldForApproval,
        _ => OperationTerm.HeldForOther,
    };

    private static OperationTerm ActionOf(string action, bool showsVendors) => action switch
    {
        OperationsReports.Held or OperationsReports.PermitStopped => OperationTerm.ActionPaused,
        "work_order.commented" => OperationTerm.ActionCommented,
        "work_order.file_added" => OperationTerm.ActionFileAdded,
        "work_order.time_added" => OperationTerm.ActionTimeAdded,
        "work_order.rescheduled" => OperationTerm.ActionRescheduled,
        "work_order.escalated" => OperationTerm.ActionEscalated,
        _ when OperationsReports.Assignments.Contains(action) => OperationTerm.ActionAssigned,
        _ when showsVendors && action.StartsWith(OfVendor, StringComparison.Ordinal) => OperationTerm.ActionOfVendor,
        _ => OperationTerm.ActionOther,
    };

    private static decimal Minutes(TimeSpan time) => decimal.Floor((decimal)time.TotalMinutes);

    /// <param name="Since">When the present pause began, or null when nobody wrote it down.</param>
    /// <param name="Total">The time of all pauses and postponements until now.</param>
    private sealed record Pause(DateTimeOffset? Since, TimeSpan Total);

    private sealed record Step(Guid WorkId, string Action, DateTimeOffset At, string Details);
}
