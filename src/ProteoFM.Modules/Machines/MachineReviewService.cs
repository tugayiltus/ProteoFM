using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Machines;

/// <summary>
/// What a planner does with messages that changed nothing, and with an alarm whose end never came. Both are notes about the
/// past: a downtime is corrected where all downtimes are, and work is finished where all work is.
/// </summary>
public sealed class MachineReviewService(
    ProteoDbContext context, OrganizationAccess access, MachineEventReader reader, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    public Task<MachineEventItem> ReviewAsync(
        ActiveSession active, Guid id, MachineEventReview request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        RequireText("note", request.Note);
        return WriteAsync(active, key, location, async (devices, token) =>
        {
            // What is seen is only read. Without AsTracking this row would be too, and its change would not be saved.
            var message = await context.MachineEvents
                .Where(row => row.Id == id && devices.Any(device => device.Id == row.DeviceId))
                .AsTracking().SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            RequireVersion(message.Version, request.Version);
            if (message.Review is null || message.ReviewedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "machine_event.nothing_to_review");
            }

            message.ReviewedBy = active.UserId;
            message.ReviewedAt = clock.GetUtcNow();
            message.ReviewNote = request.Note.Trim();
            message.Version++;
            events.Audit(
                "machine_event.reviewed", MachineEvent.Subject, id, active.UserId, new { review = message.Review.ToString() });
            await context.SaveChangesAsync(token);
            return (await reader.DescribeAsync([message], token))[0];
        }, cancellationToken);
    }

    /// <summary>Ends an alarm now. The downtime goes on until a person ends it, and the work stays as it is.</summary>
    public Task<MachineAlarmItem> EndAsync(
        ActiveSession active, Guid id, MachineAlarmEnd request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        RequireText("reason", request.Reason);
        return WriteAsync(active, key, location, async (devices, token) =>
        {
            // What is seen is only read. Without AsTracking this row would be too, and its change would not be saved.
            var alarm = await context.MachineAlarms
                .Where(row => row.Id == id && devices.Any(device => device.Id == row.DeviceId))
                .AsTracking().SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            RequireVersion(alarm.Version, request.Version);
            if (alarm.EndedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "machine_alarm.ended");
            }

            alarm.EndedAt = clock.GetUtcNow();
            alarm.EndedBy = active.UserId;
            alarm.EndReason = request.Reason.Trim();
            alarm.Version++;
            events.Audit("machine_alarm.ended", MachineAlarm.Subject, id, active.UserId);
            await context.SaveChangesAsync(token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            return (await reader.DescribeAsync([alarm], grants, active.UserId, token))[0];
        }, cancellationToken);
    }

    /// <summary>Waits for the messages that come at the same moment.</summary>
    private Task<T> WriteAsync<T>(
        ActiveSession active, WriteKey? key, string location,
        Func<IQueryable<MachineDevice>, CancellationToken, Task<T>> write, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageWorkOrders, token);
            idempotency.Complete(key, location);
            return await write(reader.Devices(scope), token);
        }, cancellationToken);

    private static void RequireText(string field, string text)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText(field, text, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private static void RequireVersion(int present, int seen)
    {
        if (present != seen)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }
}
