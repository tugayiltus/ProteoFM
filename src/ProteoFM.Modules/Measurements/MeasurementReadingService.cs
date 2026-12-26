using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

/// <param name="ReadingId">The reading. A repeated message names the one that it made first.</param>
/// <param name="IsRepeated">The same reading was there already, so nothing happened.</param>
/// <param name="ReviewReason">Set when it does not count before a planner accepts it.</param>
/// <param name="Details">The measurement now.</param>
public sealed record RecordedMeasurement(
    Guid ReadingId, bool IsRepeated, ReviewReason? ReviewReason, MeasurementDetails Details);

/// <summary>Takes the readings of people and of other systems, and the decision about those that wait.</summary>
public sealed class MeasurementReadingService(
    ProteoDbContext context, MeasurementWriter writer, MeterSettlement meters, WorkOrderReader works,
    IEnumerable<IDeviceCheck> checks, EventRecorder events, TimeProvider clock)
{
    public async Task<RecordedMeasurement> RecordAsync(
        ActiveSession active, Guid id, NewMeasurementReading request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        MeterReading? stored = null;
        var isRepeated = false;
        var details = await writer.ChangeAsync(
            active, Permission.ViewAssets, id, version: null, key, location, async (held, token) =>
            {
                // Another reading can have been in the way for a while, so the time counts from here.
                var now = clock.GetUtcNow();
                var errors = new Dictionary<string, string[]>();
                var source = ReadingSource.Of(request.Origin, request.ExternalId, request.ObservedAt, errors);
                var observedAt = MeterReadingService.TimeOf(request.ObservedAt, now, errors);
                MeterReadingService.RequireUnit(held.Meter, request.Unit);
                stored = await context.FindSentAsync(source, id, request.Value, observedAt, token);
                if (stored is not null)
                {
                    isRepeated = true;
                    return null;
                }

                await RequireInUseAsync(held.Meter, token);
                RequireValue(held.Definition, request.Value);
                await RequireWorkAsync(held, active.UserId, request.WorkOrderId, token);
                stored = new MeterReading
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = held.Meter.TenantId,
                    MeterId = id,
                    Kind = MeterReadingKind.Reading,
                    Epoch = held.Meter.Epoch,
                    Value = request.Value,
                    ObservedAt = observedAt,
                    RecordedAt = now,
                    RecordedBy = active.UserId,

                    // A decision can come after this work is finished. Its category still has to reach the corrective work.
                    WorkOrderId = request.WorkOrderId ?? await meters.FindAskingAsync(id, token),
                    Origin = source?.Origin,
                    ExternalId = source?.ExternalId,
                    DeviceId = held.Definition.DeviceId,
                    ReviewReason = await FindReasonAsync(held.Definition, observedAt, token),
                };
                context.Add(stored);
                events.Audit(
                    "measurement.read", MeterSettlement.Subject, id, active.UserId, new { readingId = stored.Id });
                return stored.ReviewReason is null
                    ? new NewPresent(stored, await meters.AnswerAsync(held.Meter, stored, token)) : null;
            }, cancellationToken);
        return new RecordedMeasurement(stored!.Id, isRepeated, stored.ReviewReason, details);
    }

    /// <summary>
    /// Decides about a reading that waits. An accepted one counts from now on as if it had come at once, and is compared with
    /// the limits of its own time.
    /// </summary>
    public Task<MeasurementDetails> DecideAsync(
        ActiveSession active, Guid id, Guid readingId, MeasurementDecision request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, version: null, key, location, async (held, token) =>
            {
                var reading = await context.MeterReadings.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == readingId && row.MeterId == id, token)
                    ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
                if (reading.ReviewReason is null
                    || await context.MeasurementReviews.AnyAsync(row => row.ReadingId == readingId, token))
                {
                    throw MeasurementRefusals.NotWaiting();
                }

                NewPresent? present = null;
                if (request.IsAccepted)
                {
                    await RequireInUseAsync(held.Meter, token);
                    present = new NewPresent(reading, await meters.AnswerAsync(held.Meter, reading, token));
                }

                context.Add(new MeasurementReview
                {
                    TenantId = held.Meter.TenantId,
                    ReadingId = readingId,
                    IsAccepted = request.IsAccepted,
                    Reason = request.Reason.Trim(),
                    DecidedBy = active.UserId,
                    DecidedAt = clock.GetUtcNow(),
                });
                events.Audit(
                    "measurement.reviewed", MeterSettlement.Subject, id, active.UserId,
                    new { readingId, isAccepted = request.IsAccepted });
                return present;
            }, cancellationToken);
    }

    /// <summary>Nothing is rounded, because a rounded value can be on the other side of a limit.</summary>
    private static void RequireValue(MeasurementDefinition definition, decimal value)
    {
        var code = !MeterValues.CanBeStored(value) ? "meter.value_range"
            : decimal.Round(value, definition.Decimals) != value ? "measurement.value_precision" : null;
        if (code is not null)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["value"] = [code] });
        }
    }

    private async Task RequireInUseAsync(Meter meter, CancellationToken cancellationToken)
    {
        if (!meter.IsActive || await meters.FindPlaceAsync(meter, cancellationToken) is null)
        {
            throw MeasurementRefusals.OutOfUse();
        }
    }

    private async Task<ReviewReason?> FindReasonAsync(
        MeasurementDefinition definition, DateTimeOffset observedAt, CancellationToken cancellationToken)
    {
        if (definition is { ReviewsInvalidDevice: true, DeviceId: { } deviceId })
        {
            foreach (var check in checks)
            {
                if (await check.FindReasonAsync(deviceId, observedAt, cancellationToken) is { } reason)
                {
                    return reason;
                }
            }
        }

        return null;
    }

    /// <summary>Only open work that asked for a reading or that an alarm made, and that the person sees.</summary>
    private async Task RequireWorkAsync(
        HeldMeasurement held, Guid userId, Guid? workOrderId, CancellationToken cancellationToken)
    {
        if (workOrderId is not null && !await works.Visible(held.Grants, userId).Unfinished()
            .Where(row => row.Id == workOrderId).OfMeasurement(context, held.Meter.Id).AnyAsync(cancellationToken))
        {
            throw MeasurementRefusals.WrongWork();
        }
    }
}
