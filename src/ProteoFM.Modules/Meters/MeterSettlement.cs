using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

/// <summary>Makes the work that follows from the readings of a meter. Whoever calls it holds the meter.</summary>
public sealed class MeterSettlement(ProteoDbContext context, ScheduledWork work, EventRecorder events, TimeProvider clock)
{
    internal const string Subject = "meter";

    /// <summary>How long the worker leaves work that asks for a reading, before it looks whether it still goes on.</summary>
    private static readonly TimeSpan LookAgain = TimeSpan.FromHours(1);

    /// <summary>
    /// Compares the present value with every active rule. It can run again at any time: a rule that is met already, or
    /// whose maintenance is not finished, makes nothing. The changes before it have to be saved.
    /// </summary>
    internal async Task SettleAsync(Meter meter, CancellationToken cancellationToken)
    {
        if (await context.FindPresentAsync(meter, cancellationToken) is not { } present
            || await FindPlaceAsync(meter, cancellationToken) is not { } place)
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
    /// The value is good again. Its work goes on, because somebody has to finish and accept it. The period of a rule by use
    /// ends only with its maintenance.
    /// </summary>
    private Task EndLevelAsync(MeterRule rule, CancellationToken cancellationToken) =>
        EndAsync(context.MeterCrossings.Where(row => row.RuleId == rule.Id), cancellationToken);

    /// <summary>
    /// A rule comes back into use. The work that it made and that still goes on also answers a value that is bad now, so only
    /// the crossings of finished work end.
    /// </summary>
    internal async Task EndFinishedAsync(MeterRule rule, CancellationToken cancellationToken)
    {
        if (rule.Condition is not MeterCondition.EveryUse)
        {
            var unfinished = context.WorkOrders.Unfinished();
            await EndAsync(
                context.MeterCrossings.Where(row => row.RuleId == rule.Id
                    && !unfinished.Any(work => work.Id == row.WorkOrderId)),
                cancellationToken);
        }
    }

    private async Task EndAsync(IQueryable<MeterCrossing> crossings, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var row in await crossings.Where(row => row.EndedAt == null).ToListAsync(cancellationToken))
        {
            row.EndedAt = now;
        }
    }

    /// <summary>
    /// Asks for a reading, unless one is asked for already or the asset is out of use. Work that ended without a present
    /// reading answered nothing, so another one asks again.
    /// </summary>
    internal async Task AskAsync(Meter meter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.MeterReadingTasks.SingleOrDefaultAsync(
            row => row.MeterId == meter.Id && row.AnsweredAt == null, cancellationToken) is { } asked)
        {
            if (await context.WorkOrders.Unfinished().AnyAsync(row => row.Id == asked.WorkOrderId, cancellationToken))
            {
                meter.AskAt = now + LookAgain;
                return;
            }

            // The index allows one open question for each meter, so this one ends before the next begins.
            asked.AnsweredAt = now;
            await context.SaveChangesAsync(cancellationToken);
        }

        if (meter.NextReadingAt > now)
        {
            meter.AskAt = meter.NextReadingAt;
            return;
        }

        if (await FindPlaceAsync(meter, cancellationToken) is not { } place)
        {
            // The asset can come back, so the worker looks again after one interval.
            meter.AskAt = now.AddDays(meter.IntervalDays);
            return;
        }

        var made = await work.MakeAsync(
            new WorkTemplate(
                meter.TenantId, meter.AssetId, CategoryId: null, meter.ReadingWorkTypeId, WorkPriority.Medium,
                meter.ReadingTitle, $"{meter.Name} ({meter.Unit})", EstimateMinutes: null, meter.NextReadingAt,
                AssigneeId: null, meter.ReadingTeamId, DepartmentId: null, RecursFromId: null, meter.ChangedBy,
                KeepsCategory: false),
            place, cancellationToken);
        context.Add(new MeterReadingTask
        {
            Id = Guid.CreateVersion7(),
            TenantId = meter.TenantId,
            MeterId = meter.Id,
            WorkOrderId = made.Id,
            AskedAt = now,
        });
        meter.AskAt = now + LookAgain;
        events.Audit("work_order.metered", WorkOrder.Subject, made.Id, null, new { meterId = meter.Id });
    }

    /// <summary>
    /// Only a reading that is the present one moves the next one and answers the work that asked for it. It is not saved yet,
    /// or does not count yet.
    /// </summary>
    /// <returns>The work that asked for it, unless it is finished.</returns>
    internal async Task<Guid?> AnswerAsync(Meter meter, MeterReading reading, CancellationToken cancellationToken)
    {
        var present = await context.FindPresentAsync(meter, cancellationToken);
        if (present is not null
            && (reading.Epoch < present.Epoch
                || (reading.Epoch == present.Epoch && reading.ObservedAt < present.ObservedAt)))
        {
            return null;
        }

        meter.NextReadingAt = reading.ObservedAt.AddDays(meter.IntervalDays);
        meter.AskAt = meter.IsActive ? meter.NextReadingAt : null;
        var asked = await context.MeterReadingTasks.SingleOrDefaultAsync(
            row => row.MeterId == meter.Id && row.AnsweredAt == null, cancellationToken);
        var now = clock.GetUtcNow();
        if (asked is null || meter.NextReadingAt <= now)
        {
            return null;
        }

        asked.AnsweredAt = now;
        return await FindUnfinishedAsync(asked, cancellationToken);
    }

    /// <returns>The work that asks for a reading now, or null.</returns>
    internal async Task<Guid?> FindAskingAsync(Guid meterId, CancellationToken cancellationToken) =>
        await context.MeterReadingTasks.AsNoTracking().SingleOrDefaultAsync(
            row => row.MeterId == meterId && row.AnsweredAt == null, cancellationToken) is { } asked
            ? await FindUnfinishedAsync(asked, cancellationToken) : null;

    private Task<Guid?> FindUnfinishedAsync(MeterReadingTask asked, CancellationToken cancellationToken) =>
        context.WorkOrders.Unfinished().Where(row => row.Id == asked.WorkOrderId).Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(cancellationToken);

    /// <returns>Null when the asset or the location, or the site, is out of use.</returns>
    internal Task<WorkPlace?> FindPlaceAsync(Meter meter, CancellationToken cancellationToken) =>
        meter.AssetId is { } assetId
            ? work.FindPlaceAsync(assetId, cancellationToken)
            : work.FindPlaceAtAsync(meter.LocationId!.Value, cancellationToken);

    /// <summary>One row for each period, so the unique index refuses a second one, whatever went wrong before.</summary>
    private async Task CrossAsync(
        Meter meter, MeterRule rule, MeterReading reading, int period, WorkPlace place, CancellationToken cancellationToken)
    {
        var made = await work.MakeAsync(
            new WorkTemplate(
                meter.TenantId, meter.AssetId, rule.CategoryId, rule.WorkTypeId, rule.Priority, rule.Title,
                rule.Description, EstimateMinutes: null, DueAt: null, AssigneeId: null, rule.TeamId, DepartmentId: null,
                RecursFromId: null, rule.ChangedBy, KeepsCategory: false),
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
