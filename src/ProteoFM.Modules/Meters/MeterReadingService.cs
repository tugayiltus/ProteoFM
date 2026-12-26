using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

/// <summary>Writes the history of a meter. Whoever sees the asset may read its meters; planners correct and reset them.</summary>
public sealed class MeterReadingService(
    ProteoDbContext context, MeterWriter writer, MeterSettlement settlement, EventRecorder events, TimeProvider clock)
{
    /// <summary>Adds a reading. A late one takes its place in the history, and the present value stays.</summary>
    public Task<MeterDetails> RecordAsync(
        ActiveSession active, Guid id, NewMeterReading request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var errors = new Dictionary<string, string[]>();
        var source = ReadingSource.Of(request.Origin, request.ExternalId, request.ObservedAt, errors);
        var observedAt = TimeOf(request.ObservedAt, now, errors);
        return writer.ChangeAsync(
            active, Permission.ViewAssets, id, version: null, key, location, async (meter, scope, token) =>
            {
                RequireUnit(meter, request.Unit);
                if (await context.FindSentAsync(source, id, request.Value, observedAt, token) is not null)
                {
                    return;
                }

                await RequireInUseAsync(meter, token);
                RequireValue(meter, request.Value);
                await RequireWorkAsync(context.SeenWork(scope, active.UserId), id, request.WorkOrderId, token);
                var epoch = await context.CountingReadings(id)
                    .Where(row => row.Kind == MeterReadingKind.Reset && row.ObservedAt <= observedAt)
                    .Select(row => (int?)row.Epoch).MaxAsync(token) ?? 0;
                var reading = new MeterReading
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = meter.TenantId,
                    MeterId = id,
                    Kind = MeterReadingKind.Reading,
                    Epoch = epoch,
                    Value = request.Value,
                    ObservedAt = observedAt,
                    RecordedAt = now,
                    RecordedBy = active.UserId,
                    WorkOrderId = request.WorkOrderId,
                    Origin = source?.Origin,
                    ExternalId = source?.ExternalId,
                };
                await RequireOrderAsync(meter, reading, token);
                context.Add(reading);
                await settlement.AnswerAsync(meter, reading, token);
                events.Audit("meter.read", MeterSettlement.Subject, id, active.UserId, new { readingId = reading.Id });
            }, cancellationToken);
    }

    /// <summary>Replaces a wrong value. The wrong line stays in the history with the reason.</summary>
    public Task<MeterDetails> CorrectAsync(
        ActiveSession active, Guid id, Guid readingId, MeterCorrection request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, version: null, key, location, async (meter, _, token) =>
            {
                await RequireInUseAsync(meter, token);
                var wrong = await context.MeterReadings.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == readingId && row.MeterId == id, token)
                    ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
                if (await context.MeterReadings.AnyAsync(row => row.CorrectsId == readingId, token))
                {
                    throw new RejectedException(RejectionKind.Conflict, "meter.already_corrected");
                }

                RequireValue(meter, request.Value);
                var reading = new MeterReading
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = meter.TenantId,
                    MeterId = id,
                    Kind = wrong.Kind,
                    Epoch = wrong.Epoch,
                    Value = request.Value,
                    ObservedAt = wrong.ObservedAt,
                    RecordedAt = clock.GetUtcNow(),
                    RecordedBy = active.UserId,
                    WorkOrderId = wrong.WorkOrderId,
                    CorrectsId = readingId,
                    Reason = request.Reason.Trim(),
                };
                await RequireOrderAsync(meter, reading, token);
                context.Add(reading);
                events.Audit(
                    "meter.corrected", MeterSettlement.Subject, id, active.UserId, new { readingId, by = reading.Id });
            }, cancellationToken);
    }

    /// <summary>The counter was replaced or set back. What it counted before stays in the use.</summary>
    public Task<MeterDetails> ResetAsync(
        ActiveSession active, Guid id, MeterReset request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        var observedAt = TimeOf(request.ObservedAt, now, errors);
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, request.Version, key, location, async (meter, _, token) =>
            {
                await RequireInUseAsync(meter, token);
                if (meter.Kind is not MeterKind.Counter)
                {
                    throw MeterService.CounterOnly();
                }

                RequireValue(meter, request.Value);
                var present = await context.FindPresentAsync(meter, token)
                    ?? throw new RejectedException(RejectionKind.Conflict, "meter.nothing_to_reset");
                if (IsMinuteOf(observedAt, present.ObservedAt))
                {
                    observedAt = present.ObservedAt;
                }

                if (observedAt < present.ObservedAt)
                {
                    RejectedException.ThrowIfAny(
                        new Dictionary<string, string[]> { ["observedAt"] = ["meter.reset_late"] });
                }

                meter.Epoch++;
                var reading = new MeterReading
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = meter.TenantId,
                    MeterId = id,
                    Kind = MeterReadingKind.Reset,
                    Epoch = meter.Epoch,
                    Value = request.Value,
                    ObservedAt = observedAt,
                    RecordedAt = now,
                    RecordedBy = active.UserId,
                    Reason = request.Reason.Trim(),
                };
                context.Add(reading);
                await settlement.AnswerAsync(meter, reading, token);
                events.Audit("meter.reset", MeterSettlement.Subject, id, active.UserId, new { readingId = reading.Id });
            }, cancellationToken);
    }

    internal static DateTimeOffset TimeOf(
        DateTimeOffset? observedAt, DateTimeOffset now, Dictionary<string, string[]> errors)
    {
        if (observedAt > now)
        {
            errors["observedAt"] = ["meter.observed_future"];
        }

        RejectedException.ThrowIfAny(errors);
        return (observedAt ?? now).ToUniversalTime();
    }

    /// <summary>A form names no seconds, so its time can lie a little before a reading of the same minute.</summary>
    private static bool IsMinuteOf(DateTimeOffset minute, DateTimeOffset moment) =>
        minute.Ticks % TimeSpan.TicksPerMinute == 0 && moment > minute && moment - minute < TimeSpan.FromMinutes(1);

    /// <summary>A value is never converted.</summary>
    internal static void RequireUnit(Meter meter, string? unit)
    {
        if (!string.Equals(unit?.Trim(), meter.Unit, StringComparison.Ordinal))
        {
            throw new RejectedException(RejectionKind.Mismatch, "meter.unit_mismatch")
            {
                Errors = new Dictionary<string, string[]> { ["unit"] = ["meter.unit_mismatch"] },
            };
        }
    }

    private static void RequireValue(Meter meter, decimal value)
    {
        if (!MeterValues.CanBeStored(value) || (meter.Kind is MeterKind.Counter && value < 0))
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["value"] = ["meter.value_range"] });
        }
    }

    private async Task RequireInUseAsync(Meter meter, CancellationToken cancellationToken)
    {
        MeterService.RequireInUse(meter);
        if (!await context.Assets.AnyAsync(row => row.Id == meter.AssetId && row.IsActive, cancellationToken))
        {
            throw MeterService.OutOfUse();
        }
    }

    /// <summary>Only open work of this meter, because a reading of finished work would move its period afterwards.</summary>
    private async Task RequireWorkAsync(
        IQueryable<WorkOrder> seen, Guid meterId, Guid? workOrderId, CancellationToken cancellationToken)
    {
        if (workOrderId is null)
        {
            return;
        }

        var isKnown = await seen.Unfinished().AnyAsync(
            work => work.Id == workOrderId
                && (context.MeterReadingTasks.Any(row => row.WorkOrderId == work.Id && row.MeterId == meterId)
                    || context.MeterCrossings.Any(row => row.WorkOrderId == work.Id
                        && context.MeterRules.Any(rule => rule.Id == row.RuleId && rule.MeterId == meterId))),
            cancellationToken);
        if (!isKnown)
        {
            throw new RejectedException(RejectionKind.Mismatch, "meter.wrong_work")
            {
                Errors = new Dictionary<string, string[]> { ["workOrderId"] = ["meter.wrong_work"] },
            };
        }
    }

    /// <summary>A counter only rises between two resets, also when a reading comes late or is corrected.</summary>
    private async Task RequireOrderAsync(Meter meter, MeterReading reading, CancellationToken cancellationToken)
    {
        if (meter.Kind is not MeterKind.Counter)
        {
            return;
        }

        var isReset = reading.Kind is MeterReadingKind.Reset;
        var others = context.CountingReadings(meter.Id)
            .Where(row => row.Epoch == reading.Epoch && row.Id != reading.CorrectsId);
        var isBroken = await others.AnyAsync(
            row => ((row.ObservedAt < reading.ObservedAt || row.Kind == MeterReadingKind.Reset) && row.Value > reading.Value)
                || ((row.ObservedAt > reading.ObservedAt || isReset) && row.Value < reading.Value),
            cancellationToken);
        if (isBroken)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["value"] = ["meter.counter_order"] });
        }
    }
}
