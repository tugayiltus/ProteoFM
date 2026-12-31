using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Machines;

/// <summary>
/// Decides what a message changes. Runs while the organization is held, so nothing changes in between. Silence is no message,
/// so it never opens and never ends anything.
/// </summary>
public sealed class MachineSettlement(
    ProteoDbContext context, ScheduledWork work, EventRecorder events, TimeProvider clock)
{
    /// <summary>Work that waits for its review is done too, so a new stop needs work of its own.</summary>
    private static readonly WorkOrderStatus[] FinishedStates =
    [
        WorkOrderStatus.PendingReview, WorkOrderStatus.Closed, WorkOrderStatus.Cancelled, WorkOrderStatus.Rejected,
    ];

    /// <returns>Why a person has to look at the message, or null.</returns>
    internal async Task<MachineReview?> SettleAsync(
        MachineEvent message, MachineDevice device, MachineCode code, CancellationToken cancellationToken)
    {
        var newest = await context.MachineEvents
            .Where(row => row.DeviceId == device.Id && row.CodeId == code.Id)
            .MaxAsync(row => (DateTimeOffset?)row.OccurredAt, cancellationToken);
        var open = await context.MachineAlarms.SingleOrDefaultAsync(
            row => row.DeviceId == device.Id && row.CodeId == code.Id && row.EndedAt == null, cancellationToken);
        return message.State is MachineEventState.Opened
            ? await OpenAsync(message, device, code, open, newest, cancellationToken)
            : await EndAsync(message, device, code, open, newest, cancellationToken);
    }

    private async Task<MachineReview?> OpenAsync(
        MachineEvent message, MachineDevice device, MachineCode code, MachineAlarm? open, DateTimeOffset? newest,
        CancellationToken cancellationToken)
    {
        if (open is not null)
        {
            // The machine says again what is known. A message from before the start would change the past.
            message.AlarmId = open.Id;
            return message.OccurredAt < open.OpenedAt ? MachineReview.OutOfOrder : null;
        }

        // A person can have ended the alarm after the last message about it.
        var lastEnd = await context.MachineAlarms
            .Where(row => row.DeviceId == device.Id && row.CodeId == code.Id)
            .MaxAsync(row => row.EndedAt, cancellationToken);
        if (newest >= message.OccurredAt || lastEnd >= message.OccurredAt)
        {
            return MachineReview.OutOfOrder;
        }

        var alarm = new MachineAlarm
        {
            Id = Guid.CreateVersion7(),
            TenantId = message.TenantId,
            DeviceId = device.Id,
            CodeId = code.Id,
            Kind = message.Kind,
            OpenedAt = message.OccurredAt,
        };
        if (code.IsDowntime && await StopAsync(alarm, device, code, cancellationToken) is { } review)
        {
            // An alarm that stayed open here would swallow every later start.
            return review;
        }

        context.Add(alarm);
        message.AlarmId = alarm.Id;
        return null;
    }

    /// <summary>
    /// A confirmed downtime: the asset has one open downtime and one unfinished follow-up work, whatever the number of alarms.
    /// </summary>
    /// <returns>Why nothing was changed and the alarm is not kept, or null.</returns>
    private async Task<MachineReview?> StopAsync(
        MachineAlarm alarm, MachineDevice device, MachineCode code, CancellationToken cancellationToken)
    {
        var isSample = await context.Assets.AnyAsync(
            row => row.Id == device.AssetId && row.SampleSetId != null, cancellationToken);
        if (isSample || await work.FindPlaceAsync(device.AssetId, cancellationToken) is not { } place)
        {
            return MachineReview.AssetOutOfUse;
        }

        // The database constraints ask for all three with every marked code.
        var (planner, workType, priority) = (code.ChangedBy!.Value, code.WorkTypeId!.Value, code.Priority!.Value);
        var downtime = await context.Downtimes.SingleOrDefaultAsync(
            row => row.AssetId == device.AssetId && row.EndedAt == null, cancellationToken);
        if (downtime is null)
        {
            if (await context.Downtimes.AnyAsync(
                row => row.AssetId == device.AssetId && row.EndedAt > alarm.OpenedAt, cancellationToken))
            {
                return MachineReview.Overlap;
            }

            downtime = new Downtime
            {
                Id = Guid.CreateVersion7(),
                TenantId = alarm.TenantId,
                AssetId = device.AssetId,
                IsPlanned = false,
                StartedAt = alarm.OpenedAt,
                Reason = code.Meaning!,
                RecordedBy = planner,
                RecordedAt = clock.GetUtcNow(),
            };
            context.Add(downtime);
            events.Audit(
                "downtime.recorded", Downtime.Subject, downtime.Id, null, new { device.AssetId, alarmId = alarm.Id });
            alarm.OpenedDowntime = true;
        }

        alarm.DowntimeId = downtime.Id;
        alarm.WorkOrderId = await FindWorkAsync(downtime, device, code, cancellationToken);
        if (alarm.WorkOrderId is null)
        {
            var made = await work.MakeAsync(
                new WorkTemplate(
                    alarm.TenantId, device.AssetId, code.CategoryId, workType, priority, code.Meaning!,
                    $"{code.Meaning} ({device.SourceSystem}, {device.Key}, {code.Code})", EstimateMinutes: null, DueAt: null,
                    AssigneeId: null, TeamId: null, DepartmentId: null, RecursFromId: null, planner, KeepsCategory: false),
                place, cancellationToken);
            events.Audit("work_order.alarmed", WorkOrder.Subject, made.Id, null, new { alarmId = alarm.Id });
            alarm.WorkOrderId = made.Id;
        }

        if (alarm.OpenedDowntime)
        {
            downtime.WorkOrderId = alarm.WorkOrderId;
        }

        return null;
    }

    /// <summary>
    /// The work of the downtime, or the one of an earlier start of the same alarm, as long as nobody finished it.
    /// </summary>
    private async Task<Guid?> FindWorkAsync(
        Downtime downtime, MachineDevice device, MachineCode code, CancellationToken cancellationToken)
    {
        var unfinished = context.WorkOrders.Where(order => !FinishedStates.Contains(order.Status));
        return await unfinished
                .Where(order => order.Id == downtime.WorkOrderId || context.MachineAlarms.Any(
                    row => row.DowntimeId == downtime.Id && row.WorkOrderId == order.Id))
                .OrderByDescending(order => order.Id == downtime.WorkOrderId).ThenBy(order => order.Id)
                .Select(order => (Guid?)order.Id).FirstOrDefaultAsync(cancellationToken)
            ?? await unfinished
                .Where(order => order.AssetId == device.AssetId && context.MachineAlarms.Any(
                    row => row.DeviceId == device.Id && row.CodeId == code.Id && row.WorkOrderId == order.Id))
                .OrderByDescending(order => order.Id)
                .Select(order => (Guid?)order.Id).FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<MachineReview?> EndAsync(
        MachineEvent message, MachineDevice device, MachineCode code, MachineAlarm? open, DateTimeOffset? newest,
        CancellationToken cancellationToken)
    {
        if (open is null)
        {
            // The same end under another id says nothing new.
            message.AlarmId = await context.MachineAlarms
                .Where(row => row.DeviceId == device.Id && row.CodeId == code.Id && row.EndedAt == message.OccurredAt)
                .Select(row => (Guid?)row.Id).FirstOrDefaultAsync(cancellationToken);
            return message.AlarmId is null ? MachineReview.EndWithoutStart : null;
        }

        message.AlarmId = open.Id;
        if (message.OccurredAt <= open.OpenedAt)
        {
            return MachineReview.EndBeforeStart;
        }

        // The machine said later that the alarm goes on.
        if (message.OccurredAt < newest)
        {
            return MachineReview.OutOfOrder;
        }

        open.EndedAt = message.OccurredAt;
        open.Version++;
        return open.DowntimeId is { } downtimeId ? await RunAgainAsync(open, downtimeId, cancellationToken) : null;
    }

    /// <summary>The last alarm of a downtime ends it. The work is not touched: people finish and approve it.</summary>
    private async Task<MachineReview?> RunAgainAsync(
        MachineAlarm ended, Guid downtimeId, CancellationToken cancellationToken)
    {
        var alarms = await context.MachineAlarms.Where(row => row.DowntimeId == downtimeId).ToListAsync(cancellationToken);
        var downtime = await context.Downtimes.SingleAsync(row => row.Id == downtimeId, cancellationToken);
        if (downtime.EndedAt is not null || alarms.Exists(row => row.EndedAt is null))
        {
            return null;
        }

        if (!alarms.Exists(row => row.OpenedDowntime) || await context.DowntimeCorrections.AnyAsync(
            row => row.DowntimeId == downtimeId, cancellationToken))
        {
            return MachineReview.HeldByPerson;
        }

        var end = alarms.Max(row => row.EndedAt);
        if (end <= downtime.StartedAt)
        {
            return MachineReview.EndBeforeStart;
        }

        downtime.EndedAt = end;
        downtime.Version++;
        events.Audit(
            "downtime.ended", Downtime.Subject, downtimeId, null, new { downtime.AssetId, alarmId = ended.Id });
        return null;
    }
}
