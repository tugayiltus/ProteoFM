using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

/// <summary>Makes the work that follows from the readings of a meter. Whoever calls it holds the meter.</summary>
public sealed class MeterSettlement(ProteoDbContext context, ScheduledWork work, EventRecorder events, TimeProvider clock)
{
    internal const string Subject = "meter";

    /// <summary>
    /// Compares the present value with every active rule. It can run again at any time: a rule that is met already, or
    /// whose maintenance is not finished, makes nothing. The changes before it have to be saved.
    /// </summary>
    internal async Task SettleAsync(Meter meter, CancellationToken cancellationToken)
    {
        if (await context.FindPresentAsync(meter, cancellationToken) is not { } present
            || await work.FindPlaceAsync(meter.AssetId, cancellationToken) is not { } place)
        {
            return;
        }

        var rules = await context.MeterRules.Where(row => row.MeterId == meter.Id && row.IsActive)
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToListAsync(cancellationToken);
        var crossings = await context.ReadCrossingsAsync(rules.ConvertAll(row => row.Id), cancellationToken);
        var use = await context.ReadUseAsync(meter.Id, cancellationToken);
        foreach (var rule in rules)
        {
            var known = crossings[rule.Id].ToList();
            if (rule.Condition is MeterCondition.EveryUse)
            {
                var target = await context.ReadTargetAsync(meter, rule, use, known, cancellationToken);
                if (target.Progress.Open is null && use.TotalOf(present.Epoch, present.Value) >= target.Total)
                {
                    await CrossAsync(meter, rule, present, target.Progress.NextPeriod, place, cancellationToken);
                }

                continue;
            }

            var isMet = rule.Condition.IsMetBy(rule.Threshold, present.Value);
            var isKnown = known.Exists(row => row.EndedAt is null);
            if (isMet && !isKnown)
            {
                await CrossAsync(
                    meter, rule, present, MeterProgress.Of(rule.StartSetAt, known).NextPeriod, place, cancellationToken);
            }
            else if (!isMet && isKnown)
            {
                await EndLevelAsync(rule, cancellationToken);
            }
        }
    }

    /// <summary>
    /// The value is good again, or nobody looks at it any more. Its work goes on, because somebody has to finish and accept
    /// it. The period of a rule by use ends only with its maintenance.
    /// </summary>
    internal async Task EndLevelAsync(MeterRule rule, CancellationToken cancellationToken)
    {
        if (rule.Condition is MeterCondition.EveryUse)
        {
            return;
        }

        var now = clock.GetUtcNow();
        foreach (var row in await context.MeterCrossings.Where(row => row.RuleId == rule.Id && row.EndedAt == null)
            .ToListAsync(cancellationToken))
        {
            row.EndedAt = now;
        }
    }

    /// <summary>Asks for a reading, unless one is asked for already or the asset is out of use.</summary>
    internal async Task AskAsync(Meter meter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.MeterReadingTasks.AnyAsync(
            row => row.MeterId == meter.Id && row.AnsweredAt == null, cancellationToken))
        {
            meter.AskAt = null;
            return;
        }

        if (await work.FindPlaceAsync(meter.AssetId, cancellationToken) is not { } place)
        {
            // The asset can come back, so the worker looks again after one interval.
            meter.AskAt = now.AddDays(meter.IntervalDays);
            return;
        }

        var made = await work.MakeAsync(
            new WorkTemplate(
                meter.TenantId, meter.AssetId, CategoryId: null, meter.ReadingWorkTypeId, WorkPriority.Medium,
                meter.ReadingTitle, $"{meter.Name} ({meter.Unit})", EstimateMinutes: null, meter.NextReadingAt,
                AssigneeId: null, meter.ReadingTeamId, DepartmentId: null, RecursFromId: null, meter.ChangedBy),
            place, cancellationToken);
        context.Add(new MeterReadingTask
        {
            Id = Guid.CreateVersion7(),
            TenantId = meter.TenantId,
            MeterId = meter.Id,
            WorkOrderId = made.Id,
            AskedAt = now,
        });
        meter.AskAt = null;
        events.Audit("work_order.metered", WorkOrder.Subject, made.Id, null, new { meterId = meter.Id });
    }

    /// <summary>One row for each period, so the unique index refuses a second one, whatever went wrong before.</summary>
    private async Task CrossAsync(
        Meter meter, MeterRule rule, MeterReading reading, int period, WorkPlace place, CancellationToken cancellationToken)
    {
        var made = await work.MakeAsync(
            new WorkTemplate(
                meter.TenantId, meter.AssetId, rule.CategoryId, rule.WorkTypeId, rule.Priority, rule.Title,
                rule.Description, EstimateMinutes: null, DueAt: null, AssigneeId: null, rule.TeamId, DepartmentId: null,
                RecursFromId: null, rule.ChangedBy),
            place, cancellationToken);
        context.Add(new MeterCrossing
        {
            Id = Guid.CreateVersion7(),
            TenantId = meter.TenantId,
            RuleId = rule.Id,
            Period = period,
            ReadingId = reading.Id,
            WorkOrderId = made.Id,
            CrossedAt = clock.GetUtcNow(),
        });
        events.Audit(
            "work_order.metered", WorkOrder.Subject, made.Id, null,
            new { meterId = meter.Id, ruleId = rule.Id, readingId = reading.Id });
    }
}
