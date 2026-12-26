using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Sla;

/// <summary>
/// Keeps the period of a piece of work in step with its state. The caller has locked the work and saves both together.
/// </summary>
public sealed class SlaClock(
    ProteoDbContext context, TenantContext tenant, EventRecorder events, Notifier notifier, TimeProvider clock)
{
    /// <summary>
    /// Begins the clock. Without a published policy the work has no targets, also not later. A sample has none either:
    /// nobody promised anything about it (ADR-0039).
    /// </summary>
    public async Task StartAsync(WorkOrder work, bool isReopened, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        // A new sample gets its mark only when it is saved.
        if (work.SampleSetId is not null || tenant.SampleSetId is not null)
        {
            return;
        }

        var policy = await context.SlaPolicies.AsNoTracking()
            .Where(row => row.PublishedAt != null && (row.FacilityId == work.FacilityId || row.FacilityId == null))
            .OrderBy(row => row.FacilityId == null).ThenByDescending(row => row.Number)
            .FirstOrDefaultAsync(cancellationToken);
        if (policy is null)
        {
            return;
        }

        // A policy is published only with a published calendar, and that one stays for good.
        var calendar = await context.WorkCalendars.AsNoTracking()
            .Where(row => row.SeriesId == policy.CalendarSeriesId && row.PublishedAt != null)
            .OrderByDescending(row => row.Number).FirstAsync(cancellationToken);
        var period = new SlaPeriod
        {
            Id = Guid.CreateVersion7(),
            TenantId = work.TenantId,
            WorkOrderId = work.Id,
            PolicyId = policy.Id,
            CalendarId = calendar.Id,
            StartedAt = clock.GetUtcNow(),
            IsReopened = isReopened,
            Priority = work.Priority,
            EscalationLevels = await context.EscalationRuleSets.AsNoTracking()
                .Where(row => row.FacilityId == work.FacilityId || row.FacilityId == null)
                .OrderBy(row => row.FacilityId == null).Select(row => row.Levels)
                .FirstOrDefaultAsync(cancellationToken) ?? [],
        };
        Compute(period, policy, calendar.Rules);
        context.Add(period);
        Follow(period, work, policy, calendar.Rules);
    }

    /// <summary>Brings the open period in step after any change of the work. Work without one stays without.</summary>
    public async Task FollowAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (await FindAsync(work, cancellationToken) is var (period, policy, calendar))
        {
            Follow(period, work, policy, calendar);
        }
    }

    /// <summary>Records and tells every level whose time has come, also those that were missed while no worker ran.</summary>
    /// <returns>False when nothing changed.</returns>
    public async Task<bool> EscalateAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var now = clock.GetUtcNow();
        if (await FindAsync(work, cancellationToken) is not var (period, policy, calendar))
        {
            return false;
        }

        if (work.SampleSetId is not null)
        {
            period.NextEscalationAt = null;
            return true;
        }

        var before = period.EscalatedLevel;
        while (period.NextEscalationAt <= now)
        {
            var level = period.EscalationLevels[period.EscalatedLevel];
            period.EscalatedLevel++;
            var escalation = new Escalation
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                WorkOrderId = work.Id,
                PeriodId = period.Id,
                Level = period.EscalatedLevel,
                Recipients = [.. level.Recipients],
                CreatedAt = now,
            };
            context.Add(escalation);
            await notifier.NotifyEscalationAsync(work, escalation, cancellationToken);
            events.Audit("work_order.escalated", WorkOrder.Subject, work.Id, null, new { level = period.EscalatedLevel });
            period.NextEscalationAt = NextEscalation(period, work, policy, calendar);
        }

        return period.EscalatedLevel > before;
    }

    private async Task<(SlaPeriod Period, SlaPolicy Policy, CalendarVersion Calendar)?> FindAsync(
        WorkOrder work, CancellationToken cancellationToken)
    {
        var period = await context.SlaPeriods
            .SingleOrDefaultAsync(row => row.WorkOrderId == work.Id && row.EndedAt == null, cancellationToken);
        if (period is null)
        {
            return null;
        }

        var policy = await context.SlaPolicies.AsNoTracking()
            .SingleAsync(row => row.Id == period.PolicyId, cancellationToken);
        var calendar = await context.WorkCalendars.AsNoTracking()
            .SingleAsync(row => row.Id == period.CalendarId, cancellationToken);
        return (period, policy, calendar.Rules);
    }

    private static bool IsPaused(WorkOrder work, SlaPolicy policy) => work.Status is WorkOrderStatus.Postponed
        || (work.Status is WorkOrderStatus.OnHold && work.HoldReason is { } reason && policy.PausingReasons.Contains(reason));

    /// <summary>For a request the decision counts, for planned work the first person.</summary>
    private static bool HasResponse(WorkOrder work) => work.IsRequest
        ? work.Status is not (WorkOrderStatus.PendingApproval or WorkOrderStatus.Cancelled)
        : work.AssigneeId is not null;

    private static void Compute(SlaPeriod period, SlaPolicy policy, CalendarVersion calendar)
    {
        DateTimeOffset? After(int? minutes) => minutes is { } working
            ? WorkingTime.Add(period.StartedAt, TimeSpan.FromMinutes(working) + period.PausedTime, calendar)
            : null;
        var target = policy.Targets.Find(row => row.Priority == period.Priority);
        period.ResolutionDueAt = After(target?.ResolutionMinutes);
        if (!period.IsReopened && period.RespondedAt is null)
        {
            period.ResponseDueAt = After(target?.ResponseMinutes);
        }
    }

    /// <summary>The next level comes only while the clock runs and somebody has to work on it.</summary>
    private static DateTimeOffset? NextEscalation(
        SlaPeriod period, WorkOrder work, SlaPolicy policy, CalendarVersion calendar)
    {
        if (period.PausedAt is not null || period.EscalatedLevel >= period.EscalationLevels.Count
            || !WorkOrderRules.Allows(work.Status, WorkOrderAction.Escalate)
            || policy.Targets.Find(row => row.Priority == period.Priority)?.ResolutionMinutes is not { } minutes)
        {
            return null;
        }

        var share = TimeSpan.FromMinutes(minutes) * period.EscalationLevels[period.EscalatedLevel].Percent / 100;
        return WorkingTime.Add(period.StartedAt, share + period.PausedTime, calendar);
    }

    private void Follow(SlaPeriod period, WorkOrder work, SlaPolicy policy, CalendarVersion calendar)
    {
        var now = clock.GetUtcNow();

        var isPaused = IsPaused(work, policy);
        if (period.PausedAt is { } pausedAt && !isPaused)
        {
            period.PausedTime += WorkingTime.Between(pausedAt, now, calendar);
            period.PausedAt = null;
            Compute(period, policy, calendar);
        }
        else if (isPaused)
        {
            period.PausedAt ??= now;
        }

        // After the pause and before the priority: the response is measured with the target that people saw until now.
        if (!period.IsReopened && period.RespondedAt is null && HasResponse(work))
        {
            period.RespondedAt = now;
        }

        if (period.Priority != work.Priority)
        {
            var before = new { Priority = period.Priority.ToString(), period.ResolutionDueAt };
            period.Priority = work.Priority;
            Compute(period, policy, calendar);
            events.Audit("sla.recalculated", WorkOrder.Subject, work.Id, null, new
            {
                from = before,
                to = new { Priority = period.Priority.ToString(), period.ResolutionDueAt },
            });
        }

        if (work.Status is WorkOrderStatus.Closed or WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected)
        {
            period.EndedAt = now;
            period.Outcome = work.Status is WorkOrderStatus.Closed ? SlaOutcome.Closed : SlaOutcome.Cancelled;
        }

        period.NextEscalationAt = NextEscalation(period, work, policy, calendar);
    }
}
