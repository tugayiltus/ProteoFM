using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>How often work is made again.</summary>
/// <param name="Mode">By calendar, or after the closing of the latest work.</param>
/// <param name="Unit">Days, weeks or months.</param>
/// <param name="Every">1 to 365 units.</param>
/// <param name="LocalMinute">0 to 1439, the minute of the day at the site. Required by calendar, and only there.</param>
/// <param name="EndsOn">The last day on which work is made.</param>
public record RecurrenceRule(
    [property: JsonRequired] RecurrenceMode Mode, [property: JsonRequired] RecurrenceUnit Unit,
    [property: JsonRequired] int Every, int? LocalMinute, DateOnly? EndsOn);

/// <param name="Version">The version that the person saw, 0 when there was no rule.</param>
public sealed record RecurrenceChange(
    [property: JsonRequired] int Version, RecurrenceMode Mode, RecurrenceUnit Unit, int Every, int? LocalMinute,
    DateOnly? EndsOn) : RecurrenceRule(Mode, Unit, Every, LocalMinute, EndsOn);

/// <summary>The newest version of the rule of a source.</summary>
/// <param name="SourceId">The work whose fields are copied. Every piece of work that the rule made leads to it.</param>
/// <param name="Version">0 when there never was a rule.</param>
/// <param name="NextAt">Empty while the rule waits for a closing, and after its end.</param>
/// <param name="LatestId">The latest piece of work: the source, or what the rule made last.</param>
/// <param name="Outcome">Set when the rule no longer counts.</param>
public sealed record RecurrenceState(
    Guid SourceId, int Version, RecurrenceRule? Rule, DateTimeOffset? NextAt, Guid LatestId, RecurrenceOutcome? Outcome);

/// <summary>Keeps the rules by which work is made again. The worker makes the work.</summary>
public sealed class RecurrenceService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private const int AnchorYears = 10;

    public Task<RecurrenceState> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await reader.FindAsync(grants, active.UserId, id, token);
            var sourceId = row.RecursFromId ?? row.Id;
            var rule = await context.Recurrences.AsNoTracking().Where(version => version.SourceId == sourceId)
                .OrderByDescending(version => version.Number).FirstOrDefaultAsync(token);
            return Describe(sourceId, rule);
        }, cancellationToken);
    }

    /// <summary>Sets the rule, or replaces it by a new version. The work that was made stays.</summary>
    public Task<RecurrenceState> SetAsync(
        ActiveSession active, Guid id, RecurrenceChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        RejectedException.ThrowIfAny(ErrorsOf(change));
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var (row, current) = await LockAsync(active, grants, id, change.Version, token);
            WorkOrderRefusals.RefuseSample(row);
            if (row.Status is WorkOrderStatus.PendingApproval or WorkOrderStatus.Rejected or WorkOrderStatus.Cancelled)
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            var now = clock.GetUtcNow();
            var sourceId = row.RecursFromId ?? row.Id;
            var source = await context.WorkOrders.SingleAsync(work => work.Id == sourceId, token);
            var zone = await context.FindZoneAsync(source.FacilityId, token);
            var rule = new Recurrence
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                SourceId = sourceId,
                Number = change.Version + 1,
                Mode = change.Mode,
                Unit = change.Unit,
                Every = change.Every,
                LocalMinute = change.LocalMinute,
                EndsOn = change.EndsOn,
                AnchorOn = AnchorOf(source, DayOf(now, zone), zone),
                LatestId = current?.LatestId ?? sourceId,
                LastOn = current?.LastOn,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            await PlanAsync(rule, row, zone, now, token);
            if (rule.EndedAt is not null || rule.EndsOn < DayOf(now, zone))
            {
                RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["endsOn"] = ["recurrence.ends_too_early"] });
            }

            if (current is { EndedAt: null })
            {
                // Saved first, because the database allows one rule in force for a source.
                current.End(RecurrenceOutcome.Replaced, now);
                await context.SaveChangesAsync(token);
            }

            context.Add(rule);
            events.Audit("work_order.recurrence_set", WorkOrder.Subject, sourceId, active.UserId, new { version = rule.Number });
            await context.SaveChangesAsync(token);
            return Describe(sourceId, rule);
        }, cancellationToken);
    }

    public Task<RecurrenceState> StopAsync(
        ActiveSession active, Guid id, WorkOrderStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(step);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var (_, rule) = await LockAsync(active, grants, id, step.Version, token);
            if (rule is not { EndedAt: null })
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            rule.End(RecurrenceOutcome.Stopped, clock.GetUtcNow());
            events.Audit(
                "work_order.recurrence_stopped", WorkOrder.Subject, rule.SourceId, active.UserId,
                new { version = rule.Number });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return Describe(rule.SourceId, rule);
        }, cancellationToken);
    }

    /// <summary>Tells a rule by closing what happened to its latest work. Has to run before the change is saved.</summary>
    internal async Task FollowAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        if (!context.Entry(work).Property(row => row.Status).IsModified)
        {
            return;
        }

        var rules = await context.Recurrences.FromSql(
            $"""
            SELECT * FROM org.work_order_recurrences
            WHERE latest_id = {work.Id} AND mode = 'Closing' AND ended_at IS NULL FOR UPDATE
            """).ToListAsync(cancellationToken);
        if (rules is not [var rule])
        {
            return;
        }

        var now = clock.GetUtcNow();
        if (work.Status is WorkOrderStatus.Cancelled)
        {
            rule.End(RecurrenceOutcome.Finished, now);
        }
        else
        {
            Plan(rule, work, await context.FindZoneAsync(work.FacilityId, cancellationToken), now);
        }

        if (rule.EndedAt is not null)
        {
            events.AuditRecurrenceEnd(rule);
        }
    }

    private static void Plan(Recurrence rule, WorkOrder latest, TimeZoneInfo zone, DateTimeOffset now)
    {
        if (latest.ClosedAt is { } closedAt)
        {
            rule.Await(rule.NextAfterClosing(zone, closedAt), now);
        }
        else
        {
            rule.AwaitClosing();
        }
    }

    private static Dictionary<string, string[]> ErrorsOf(RecurrenceChange change)
    {
        var errors = new Dictionary<string, string[]>();
        if (change.Every is < 1 or > Recurrence.LongestDistance)
        {
            errors["every"] = ["recurrence.every_range"];
        }

        if (change.Mode is RecurrenceMode.Calendar
            ? change.LocalMinute is null or < 0 or > Recurrence.LastMinute
            : change.LocalMinute is not null)
        {
            errors["localMinute"] = ["recurrence.local_minute"];
        }

        return errors;
    }

    private static DateOnly DayOf(DateTimeOffset time, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);

    /// <summary>Any day can be entered as due. The limit keeps the way to the next day short, and inside the calendar.</summary>
    private static DateOnly AnchorOf(WorkOrder source, DateOnly today, TimeZoneInfo zone)
    {
        var day = DayOf(source.DueAt ?? source.CreatedAt, zone);
        var (first, last) = (today.AddYears(-AnchorYears), today.AddYears(AnchorYears));
        return day < first ? first : day > last ? last : day;
    }

    private static RecurrenceState Describe(Guid sourceId, Recurrence? rule) => rule is null
        ? new(sourceId, 0, null, null, sourceId, null)
        : new(
            sourceId, rule.Number, new(rule.Mode, rule.Unit, rule.Every, rule.LocalMinute, rule.EndsOn), rule.NextAt,
            rule.LatestId, rule.Outcome);

    /// <param name="chosen">The work on which the planner sets the rule. A closing rule follows it after a cancelled one.</param>
    private async Task PlanAsync(
        Recurrence rule, WorkOrder chosen, TimeZoneInfo zone, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (rule.Mode is RecurrenceMode.Calendar)
        {
            rule.Await(rule.NextByCalendar(zone, now), now);
            return;
        }

        var latest = await context.WorkOrders.AsNoTracking()
            .SingleAsync(work => work.Id == rule.LatestId, cancellationToken);
        if (latest.Status is WorkOrderStatus.Cancelled)
        {
            latest = chosen;
            rule.LatestId = chosen.Id;
        }

        Plan(rule, latest, zone, now);
    }

    /// <summary>
    /// Holds the source and the latest work. The worker and whoever closes work need one of them before they change the
    /// rule, so the rule stays as it is read. Everybody takes work before its rule, so nobody waits in a circle.
    /// </summary>
    private async Task<(WorkOrder Work, Recurrence? Rule)> LockAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, int version, CancellationToken cancellationToken)
    {
        var sourceId = await context.WorkOrders.Where(work => work.Id == id)
            .Select(work => work.RecursFromId ?? work.Id).SingleOrDefaultAsync(cancellationToken);
        await context.LockWorkOrderAsync(sourceId, cancellationToken);
        var latestId = await context.Recurrences.Where(rule => rule.SourceId == sourceId)
            .OrderByDescending(rule => rule.Number).Select(rule => rule.LatestId).FirstOrDefaultAsync(cancellationToken);
        await context.LockWorkOrderAsync(latestId, cancellationToken);
        await context.LockWorkOrderAsync(id, cancellationToken);
        var row = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }

        var current = await context.Recurrences.Where(rule => rule.SourceId == sourceId)
            .OrderByDescending(rule => rule.Number).FirstOrDefaultAsync(cancellationToken);
        return (current?.Number ?? 0) == version
            ? (row, current)
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
