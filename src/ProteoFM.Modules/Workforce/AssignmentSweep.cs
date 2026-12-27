using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Trials;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>
/// Gives out the open work of the sites that chose the automatic mode. The assignment, the booking and the entry in the
/// history belong to one transaction. What a planner decided stays (ADR-0052).
/// </summary>
public sealed partial class AssignmentSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<AssignmentSweep> logger)
{
    private const int WorkPerSite = 50;

    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(1);

    /// <returns>The number of pieces of work that got a person.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        await DueRecords.HandleAsync(
            FindAsync,
            async (due, token) =>
            {
                if (await TakeUpAsync(due, token) is not { } waiting)
                {
                    return false;
                }

                foreach (var id in waiting)
                {
                    try
                    {
                        count += await AssignAsync(due, id, token) ? 1 : 0;
                    }
                    catch (Exception error) when (!token.IsCancellationRequested)
                    {
                        // The others do not wait for it. The next run tries it again.
                        LogFailure(logger, id, error.GetType().Name, error.StackTrace);
                    }
                }

                return true;
            },
            (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace), cancellationToken);
        return count;

        async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken token)
        {
            await using var scope = scopes.CreateAsyncScope();
            var now = clock.GetUtcNow();
            return await scope.ServiceProvider.GetRequiredService<ProteoDbContext>().AssignmentPolicies
                .IgnoreQueryFilters()
                .Where(row => row.Mode == AssignmentMode.Automatic && row.NextRunAt <= now
                    && !passed.Contains(row.FacilityId))
                .OrderBy(row => row.NextRunAt).ThenBy(row => row.FacilityId).Take(DueRecords.BatchSize)
                .Select(row => new DueRecord(row.TenantId, row.FacilityId)).ToListAsync(token);
        }
    }

    /// <summary>Takes the site for this run, so that another worker leaves it, and names its open work.</summary>
    /// <returns>Null when another worker or a person was faster, or when the trial is over and nothing changes.</returns>
    private async Task<List<Guid>?> TakeUpAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var gate = services.GetRequiredService<TrialGate>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync<List<Guid>?>(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                if (!await gate.MayWriteAsync(token))
                {
                    return null;
                }

                var policies = await context.AssignmentPolicies.FromSql(
                    $"""
                    SELECT * FROM org.assignment_policies
                    WHERE facility_id = {due.Id} AND mode = 'Automatic' AND next_run_at <= {now}
                    FOR UPDATE SKIP LOCKED
                    """).ToListAsync(token);
                if (policies is not [var policy])
                {
                    return null;
                }

                policy.NextRunAt = now + Pause;
                await context.SaveChangesAsync(token);
                // What waits longest for a look comes first, so that work without a candidate does not hold up the rest.
                return await Waiting(context).Where(row => row.FacilityId == due.Id)
                    .Select(row => new
                    {
                        row.Id,
                        CheckedAt = context.AssignmentChecks.Where(check => check.WorkOrderId == row.Id)
                            .Select(check => (DateTimeOffset?)check.CheckedAt).FirstOrDefault(),
                        row.Year,
                        row.Sequence,
                    })
                    .OrderBy(row => row.CheckedAt != null).ThenBy(row => row.CheckedAt)
                    .ThenBy(row => row.Year).ThenBy(row => row.Sequence)
                    .Take(WorkPerSite).Select(row => row.Id).ToListAsync(token);
            },
            cancellationToken);
    }

    /// <returns>False when nobody fits, or when a person was faster.</returns>
    private async Task<bool> AssignAsync(DueRecord site, Guid workId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var assistant = services.GetRequiredService<AssignmentAssistant>();
        var rules = services.GetRequiredService<BookingRules>();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(site.TenantId, null),
            async token =>
            {
                var rows = await context.WorkOrders.FromSql(
                    $"SELECT * FROM org.work_orders WHERE id = {workId} FOR UPDATE SKIP LOCKED").ToListAsync(token);
                // A planner can have decided about the work or about the mode since the list was read.
                if (rows is not [var work] || !await Waiting(context).AnyAsync(row => row.Id == workId, token)
                    || (await context.ReadPolicyAsync(site.Id, token)).Mode is not AssignmentMode.Automatic)
                {
                    return false;
                }

                var proposal = await assistant.ProposeAsync(work, [], token);
                if (proposal is not { MembershipId: { } person, Time: { } time, Shift: { } shift })
                {
                    await NoteAsync(context, work, proposal.Refusal!, token);
                    await context.SaveChangesAsync(token);
                    return false;
                }

                await rules.HoldPersonAsync(person, token);
                if ((await rules.CheckAsync(work, person, time, null, token)).Refusal is not null)
                {
                    // Somebody booked the person at this moment. The next run looks again.
                    return false;
                }

                await GiveAsync(services, work, person, time, shift, proposal.BookedMinutes, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    private async Task GiveAsync(
        IServiceProvider services, WorkOrder work, Guid person, TimeSlot time, ShiftOccurrence shift, int bookedMinutes,
        CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<ProteoDbContext>();
        var booking = new Booking
        {
            Id = Guid.CreateVersion7(),
            TenantId = work.TenantId,
            WorkOrderId = work.Id,
            MembershipId = person,
            StartsAt = time.StartsAt,
            EndsAt = time.EndsAt,
            ShiftId = shift.Shift.Id,
            ShiftOn = shift.On,
            IsAutomatic = true,
            CreatedBy = null,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(booking);
        work.AssigneeId = person;
        work.Status = WorkOrderRules.StatusFor(person);
        await services.GetRequiredService<BookingKeeper>().ForgetCheckAsync(work.Id, cancellationToken);
        await services.GetRequiredService<Notifier>().NotifyAssigneeAsync(
            work, NotificationKind.Assigned, actorUserId: null, cancellationToken);
        await services.GetRequiredService<SlaClock>().FollowAsync(work, cancellationToken);
        work.Version++;
        services.GetRequiredService<EventRecorder>().Audit(
            "work_order.assigned_automatically", WorkOrder.Subject, work.Id, null, new
            {
                FromId = (Guid?)null,
                ToId = person,
                BookingId = booking.Id,
                booking.StartsAt,
                booking.EndsAt,
                BookedMinutes = bookedMinutes,
            });
    }

    /// <summary>Open work without a person that no planner took away from somebody.</summary>
    private static IQueryable<WorkOrder> Waiting(ProteoDbContext context) => context.WorkOrders.AsNoTracking()
        .Where(row => row.Status == WorkOrderStatus.Open && row.AssigneeId == null && row.SampleSetId == null
            && !context.AssignmentChecks.Any(check =>
                check.WorkOrderId == row.Id && check.Code == ScheduleRefusals.LeftByHand));

    private async Task NoteAsync(
        ProteoDbContext context, WorkOrder work, string code, CancellationToken cancellationToken)
    {
        var check = await context.AssignmentChecks.SingleOrDefaultAsync(
            row => row.WorkOrderId == work.Id, cancellationToken);
        if (check is null)
        {
            check = new AssignmentCheck
            {
                TenantId = work.TenantId,
                WorkOrderId = work.Id,
                Code = code,
                CheckedAt = clock.GetUtcNow(),
            };
            context.Add(check);
        }

        check.Code = code;
        check.CheckedAt = clock.GetUtcNow();
    }

    [LoggerMessage(LogLevel.Error, "The assignment of {Id} failed: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
