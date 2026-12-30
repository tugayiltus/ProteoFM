using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkPermits;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Version">The version the person has seen.</param>
public sealed record WorkOrderStep([property: JsonRequired] int Version);

/// <param name="Version">The version the person has seen.</param>
/// <param name="Reason">Why the work rests.</param>
/// <param name="Note">Required when the reason is another one.</param>
public sealed record WorkOrderHold(
    [property: JsonRequired] int Version, [property: JsonRequired] HoldReason Reason, string? Note);

/// <param name="StartedAt">When the work began.</param>
/// <param name="EndedAt">At most one day later and not in the future.</param>
/// <param name="Note">What the time was for.</param>
/// <param name="Activity">Without it, the work itself.</param>
public sealed record NewTimeEntry(
    [property: JsonRequired] DateTimeOffset StartedAt, [property: JsonRequired] DateTimeOffset EndedAt, string? Note,
    TimeActivity? Activity = null);

/// <summary>What the time cost, at the rate that was valid when it was counted. A later rate does not change it.</summary>
/// <param name="RateStartsOn">Says together with <paramref name="RateId"/> which version of the rate it was.</param>
public sealed record TimeEntryCost(
    decimal HourlyRate, string Currency, Guid RateId, DateOnly RateStartsOn, decimal Total);

/// <param name="PersonName">Null when the person is not a member any more.</param>
/// <param name="EndedAt">Null while the timer runs.</param>
/// <param name="Minutes">Null while the timer runs.</param>
/// <param name="Cost">Null when no rate fits, and for everybody who may not read the rate.</param>
public sealed record TimeEntryItem(
    Guid Id, TimeEntryKind Kind, TimeActivity Activity, string? PersonName, DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt, int? Minutes, string? Note, TimeEntryCost? Cost);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Solution">What was done.</param>
/// <param name="ClosureCodeId">An active code. The category decides whether one is needed.</param>
public sealed record WorkOrderSubmission(int Version, string Solution, Guid? ClosureCodeId);

/// <summary>What the assigned technician does with the work in the field.</summary>
public sealed class ExecutionService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    WorkOrderReader reader, WorkTimer timer, CostRecorder costs, CostReader costReader, EvidenceCheck evidence, SlaClock slaClock, Notifier notifier,
    BookingKeeper bookings, FieldRuleGate fieldRules, PermitGate permits, LastControls lastControls, TimeProvider clock)
{
    private const int LongestMinutes = 24 * 60;

    /// <summary>The assigned person has seen the work. Reading it alone changes nothing.</summary>
    public Task<WorkOrderDetails> ViewAsync(
        ActiveSession active, Guid id, WorkOrderStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        return MoveAsync(active, id, step.Version, WorkOrderAction.View, key, location, (row, _) =>
        {
            row.Status = WorkOrderStatus.Viewed;
            events.Audit("work_order.viewed", WorkOrder.Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> StartAsync(
        ActiveSession active, Guid id, WorkOrderStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        return MoveAsync(active, id, step.Version, WorkOrderAction.Start, key, location, async (row, token) =>
        {
            await permits.RequireAsync(row, active.UserId, token);
            await fieldRules.RequireAsync(row, FieldStage.Start, active.UserId, solution: null, token);
            await context.RequirePartsAsync(row, token);
            row.Status = WorkOrderStatus.InProgress;
            var entry = timer.Start(row, active.UserId);
            // The same moment, so that the round shows who has begun it.
            row.RoundStartedAt ??= entry.StartedAt;
            events.Audit("work_order.started", WorkOrder.Subject, id, active.UserId);
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> HoldAsync(
        ActiveSession active, Guid id, WorkOrderHold hold, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hold);
        Check(hold);
        return MoveAsync(active, id, hold.Version, WorkOrderAction.Hold, key, location, async (row, token) =>
        {
            row.Status = WorkOrderStatus.OnHold;
            row.HoldReason = hold.Reason;
            row.HoldNote = Trimmed(hold.Note);
            await timer.StopAsync(id, token);
            events.Audit("work_order.held", WorkOrder.Subject, id, active.UserId, new { hold.Reason });
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> ResumeAsync(
        ActiveSession active, Guid id, WorkOrderStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        return MoveAsync(active, id, step.Version, WorkOrderAction.Resume, key, location, async (row, token) =>
        {
            await permits.RequireAsync(row, active.UserId, token);
            row.Status = WorkOrderStatus.InProgress;
            row.HoldReason = null;
            row.HoldNote = null;
            timer.Start(row, active.UserId);
            events.Audit("work_order.resumed", WorkOrder.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Delivers the work for review. Nothing changes when a piece of evidence is missing.</summary>
    public Task<WorkOrderDetails> SubmitAsync(
        ActiveSession active, Guid id, WorkOrderSubmission submission, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submission);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("solution", submission.Solution, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        return MoveAsync(active, id, submission.Version, WorkOrderAction.Submit, key, location, async (row, token) =>
        {
            await timer.StopAsync(id, token);
            await permits.RequireHandedBackAsync(id, token);
            await evidence.RequireAsync(row, active.UserId, submission.ClosureCodeId, token);
            await fieldRules.RequireAsync(row, FieldStage.HandIn, active.UserId, submission.Solution, token);
            row.Status = WorkOrderStatus.PendingReview;
            row.Solution = submission.Solution.Trim();
            row.ClosureCodeId = submission.ClosureCodeId;
            row.SubmittedBy = active.UserId;
            row.SubmittedAt = clock.GetUtcNow();
            row.ReviewNote = null;
            events.Audit("work_order.submitted", WorkOrder.Subject, id, active.UserId);
            await lastControls.RequestAsync(row, token);
            notifier.Notify(
                row, Notifier.StepKey(row, NotificationKind.Submitted), active.UserId,
                (await notifier.PlannersOfAsync(row, token))
                    .Select(user => new NotificationTarget(user, NotificationKind.Submitted)));
        }, cancellationToken);
    }

    /// <summary>The time that was worked, the latest first. Whoever sees the work sees it.</summary>
    public Task<Page<TimeEntryItem>> ListTimeAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, id, token);
            var rows = context.TimeEntries.AsNoTracking().Where(entry => entry.WorkOrderId == work.Id);
            var found = await Describe(rows.OrderByDescending(entry => entry.StartedAt)
                .ThenByDescending(entry => entry.Id).Skip(page.Offset).Take(page.Size), grants, active.UserId)
                .ToListAsync(token);
            return new Page<TimeEntryItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Adds time that no timer measured.</summary>
    public Task<TimeEntryItem> AddTimeAsync(
        ActiveSession active, Guid id, NewTimeEntry time, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(time);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", time.Note, Lengths.Reason);
        var length = (time.EndedAt - time.StartedAt).TotalMinutes;
        if (time.Activity is { } chosen && !Enum.IsDefined(chosen))
        {
            errors["activity"] = ["not_supported"];
        }

        if (length is < 1 or > LongestMinutes)
        {
            errors["endedAt"] = ["work_order.time_range"];
        }
        else if (time.EndedAt > clock.GetUtcNow())
        {
            errors["endedAt"] = ["work_order.time_future"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var work = await FindOwnAsync(active, id, grants, WorkOrderAction.AddTime, token);
            await RequireUnmeasuredAsync(active.UserId, time, token);
            var entry = new TimeEntry
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                WorkOrderId = id,
                UserId = active.UserId,
                Kind = TimeEntryKind.Manual,
                Activity = time.Activity ?? TimeActivity.Work,
                StartedAt = time.StartedAt.ToUniversalTime(),
                EndedAt = time.EndedAt.ToUniversalTime(),
                Minutes = WorkTimer.MinutesBetween(time.StartedAt, time.EndedAt),
                Note = Trimmed(time.Note),
            };
            context.Add(entry);
            await costs.CountTimeAsync([entry], token);
            events.Audit("work_order.time_added", WorkOrder.Subject, id, active.UserId, new { entry.Minutes });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await Describe(context.TimeEntries.AsNoTracking().Where(row => row.Id == entry.Id), grants, active.UserId)
                .SingleAsync(token);
        }, cancellationToken);
    }

    /// <summary>Another reason needs words. The technician and the dispatcher follow the same rule.</summary>
    internal static void Check(WorkOrderHold hold)
    {
        var errors = new Dictionary<string, string[]>();
        if (hold.Reason == HoldReason.Other)
        {
            errors.CheckText("note", hold.Note, Lengths.Reason);
        }
        else
        {
            errors.CheckOptionalText("note", hold.Note, Lengths.Reason);
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>
    /// Time that a timer of the person measured, or measures now, is not written a second time. A later timer starts at the
    /// present moment, so it never reaches back into this entry.
    /// </summary>
    private async Task RequireUnmeasuredAsync(Guid userId, NewTimeEntry time, CancellationToken cancellationToken)
    {
        var startedAt = time.StartedAt.ToUniversalTime();
        var endedAt = time.EndedAt.ToUniversalTime();
        if (await context.TimeEntries.AnyAsync(
            entry => entry.UserId == userId && entry.Kind == TimeEntryKind.Timer && entry.StartedAt < endedAt
                && (entry.EndedAt == null || entry.EndedAt > startedAt), cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "work_order.time_overlap");
        }
    }

    private IQueryable<TimeEntryItem> Describe(
        IQueryable<TimeEntry> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var lines = AccessRules.ScopeOf(grants, Permission.ViewStockCosts) is null
            ? context.CostEntries.Where(_ => false)
            : costReader.Visible(grants, userId).Shown;
        return rows.Select(entry => new TimeEntryItem(
            entry.Id, entry.Kind, entry.Activity,
            context.MemberProfiles.Where(profile => profile.UserId == entry.UserId)
                .Select(profile => profile.DisplayName).FirstOrDefault(),
            entry.StartedAt, entry.EndedAt, entry.Minutes, entry.Note,
            (from line in lines
             where line.TimeEntryId == entry.Id
             join rate in context.CostRates on line.RateId equals rate.Id
             select new TimeEntryCost(rate.HourlyRate, line.Currency, rate.Id, rate.StartsOn, line.Amount))
                .FirstOrDefault()));
    }

    private Task<WorkOrderDetails> MoveAsync(
        ActiveSession active, Guid id, int version, WorkOrderAction action, WriteKey? key, string location,
        Func<WorkOrder, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var row = await FindOwnAsync(active, id, grants, action, token);
            if (row.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(row, token);
            await slaClock.FollowAsync(row, token);
            await bookings.FollowAsync(row, token);
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("work_order.timer_running", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Only the assigned person works on it, a planner does not. The record stays locked until the end.</summary>
    private async Task<WorkOrder> FindOwnAsync(
        ActiveSession active, Guid id, IReadOnlyCollection<AccessGrant> grants, WorkOrderAction action,
        CancellationToken cancellationToken)
    {
        await context.LockWorkOrderAsync(id, cancellationToken);
        var row = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        if (!await reader.IsWorkerAsync(row, grants, active.UserId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }

        return WorkOrderRules.Allows(row.Status, action) ? row : throw WorkOrderRefusals.WrongStatus();
    }
}
