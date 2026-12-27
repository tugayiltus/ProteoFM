using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Measurements;

/// <summary>Compares a reading with the limits, and opens or ends the alarm. The caller holds the measurement.</summary>
public sealed class MeasurementSettlement(
    ProteoDbContext context, MeterSettlement meters, CorrectiveWork corrective, EventRecorder events, TimeProvider clock)
{
    /// <summary>
    /// Only the present reading says something about now. A late one, one that waits for a planner and an old sample of an
    /// import, after which the next one was late already when it came, open and end nothing. The time that a planner takes for
    /// a decision does not make a reading old. The reading has to be saved.
    /// </summary>
    /// <param name="meter">The measurement.</param>
    /// <param name="reading">The new reading, or the one that a planner has just accepted.</param>
    /// <param name="askedBy">The work that asked for it.</param>
    /// <param name="cancellationToken">Stops the comparison.</param>
    internal async Task JudgeAsync(Meter meter, MeterReading reading, Guid? askedBy, CancellationToken cancellationToken)
    {
        if (reading.ObservedAt.AddDays(meter.IntervalDays) <= reading.RecordedAt
            || (await context.FindPresentAsync(meter, cancellationToken))?.Id != reading.Id
            || await FindLimitAsync(meter.Id, reading.ObservedAt, cancellationToken) is not { } limit)
        {
            return;
        }

        var open = await context.MeasurementAlarms.SingleOrDefaultAsync(
            row => row.MeterId == meter.Id && row.EndedAt == null, cancellationToken);
        var isBroken = limit.IsBrokenBy(reading.Value);
        if (isBroken && open is null)
        {
            await OpenAsync(meter, limit, reading, askedBy, cancellationToken);
        }
        else if (!isBroken && open is not null)
        {
            // The work goes on, because somebody has to finish and accept it.
            open.EndedAt = reading.ObservedAt;
            open.EndingReadingId = reading.Id;
            events.Audit(
                "measurement.alarm_ended", MeterSettlement.Subject, meter.Id, null,
                new { alarmId = open.Id, readingId = reading.Id });
        }
    }

    private Task<MeasurementLimit?> FindLimitAsync(
        Guid meterId, DateTimeOffset observedAt, CancellationToken cancellationToken) =>
        context.MeasurementLimits.AsNoTracking().Where(row => row.MeterId == meterId && row.ValidFrom <= observedAt)
            .OrderByDescending(row => row.ValidFrom).ThenByDescending(row => row.Number)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// The work that the reading names, or else the one that asked for it. When one of them has a sensitive category, that one
    /// comes first, so the corrective work never loses the category. After a decision the work that asked can have been
    /// answered by something else, so the one that was open when the reading came counts too.
    /// </summary>
    private async Task<Guid?> FindOriginAsync(
        MeterReading reading, Guid? askedBy, CancellationToken cancellationToken)
    {
        if (reading.WorkOrderId is not { } named)
        {
            return askedBy;
        }

        List<Guid> works = [named];
        if (askedBy is { } answered)
        {
            works.Add(answered);
        }

        if (reading.ReviewReason is not null)
        {
            works.AddRange(await context.MeterReadingTasks
                .Where(row => row.MeterId == reading.MeterId && row.AskedAt <= reading.RecordedAt
                    && (row.AnsweredAt == null || row.AnsweredAt > reading.RecordedAt))
                .Select(row => row.WorkOrderId).ToListAsync(cancellationToken));
        }

        var sensitive = await context.WorkOrders
            .Where(row => works.Contains(row.Id)
                && context.RequestCategories.Any(category => category.Id == row.CategoryId && category.IsSensitive))
            .Select(row => row.Id).ToListAsync(cancellationToken);
        return sensitive.Count == 0 || sensitive.Contains(named) ? named : sensitive[0];
    }

    private async Task OpenAsync(
        Meter meter, MeasurementLimit limit, MeterReading reading, Guid? askedBy, CancellationToken cancellationToken)
    {
        Guid? workOrderId = null;
        if (limit.MakesWork && await meters.FindPlaceAsync(meter, cancellationToken) is { } place)
        {
            var value = reading.Value.ToString("0.####", CultureInfo.InvariantCulture);
            workOrderId = await corrective.MakeForAlarmAsync(
                new AlarmOrder(
                    meter, limit.Title!, limit.Priority!.Value, $"{meter.Name}: {value} {meter.Unit}", limit.CreatedBy,
                    await FindOriginAsync(reading, askedBy, cancellationToken)),
                place, cancellationToken);
        }

        var alarm = new MeasurementAlarm
        {
            Id = Guid.CreateVersion7(),
            TenantId = meter.TenantId,
            MeterId = meter.Id,
            LimitId = limit.Id,
            ReadingId = reading.Id,
            WorkOrderId = workOrderId,
            StartedAt = reading.ObservedAt,
            OpenedAt = clock.GetUtcNow(),
        };
        context.Add(alarm);
        events.Audit(
            "measurement.alarm_opened", MeterSettlement.Subject, meter.Id, null,
            new { alarmId = alarm.Id, readingId = reading.Id, workOrderId });
    }
}
