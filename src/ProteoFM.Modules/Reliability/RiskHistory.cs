using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Telemetry;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <summary>
/// The records of an asset that the method uses. <see cref="KnownAt"/> gives them as they were at a moment, so a check
/// against the past never sees what came later.
/// </summary>
public sealed record RiskRecords(
    IReadOnlyList<RiskRecords.Sensor> Sensors, IReadOnlyList<RiskRecords.Downtime> Stops,
    IReadOnlyList<RiskRecords.Repair> Repairs)
{
    /// <summary>The unplanned downtimes and repairs that were known at a moment. One failure is counted once.</summary>
    public (IReadOnlyList<Failure> Failures, DateTimeOffset? KnownSince) KnownAt(DateTimeOffset at)
    {
        var stops = Stops.Where(row => row.RecordedAt <= at).Select(row => (row.Id, row.WorkOrderId, Values: row.At(at)))
            .Where(row => row.Values.StartedAt <= at).ToList();
        var followed = stops.Select(row => row.WorkOrderId).OfType<Guid>().ToHashSet();
        var repairs = Repairs.Where(row => row.CreatedAt <= at && !(row.CancelledAt <= at)).ToList();
        var failures = stops.Where(row => !row.Values.IsPlanned)
            .Select(row => new Failure(row.Values.StartedAt, new(RiskSourceKind.Downtime, row.Id)))
            .Concat(repairs.Where(row => !followed.Contains(row.Id))
                .Select(row => new Failure(row.CreatedAt, new(RiskSourceKind.WorkOrder, row.Id))))
            .OrderBy(row => row.At).ToList();
        var known = stops.Select(row => (DateTimeOffset?)row.Values.StartedAt)
            .Concat(repairs.Select(row => (DateTimeOffset?)row.CreatedAt)).Min();
        return (failures, known);
    }

    public sealed record Sensor(Guid Id, string Unit, DateTimeOffset CreatedAt);

    /// <param name="Before">The values before each correction, with the time of the correction.</param>
    public sealed record Downtime(
        Guid Id, bool IsPlanned, DateTimeOffset StartedAt, DateTimeOffset RecordedAt, Guid? WorkOrderId,
        IReadOnlyList<Correction> Before)
    {
        /// <summary>The first correction after the moment holds the values of that moment.</summary>
        public (bool IsPlanned, DateTimeOffset StartedAt) At(DateTimeOffset at) =>
            Before.Where(row => row.CorrectedAt > at).MinBy(row => row.CorrectedAt) is { } old
                ? (old.IsPlanned, old.StartedAt)
                : (IsPlanned, StartedAt);
    }

    public sealed record Correction(DateTimeOffset CorrectedAt, bool IsPlanned, DateTimeOffset StartedAt);

    public sealed record Repair(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset? CancelledAt);
}

/// <summary>Reads what the method of the risks needs. It never counts work of a sensitive category.</summary>
public sealed class RiskHistory(ProteoDbContext context)
{
    private const string WorkCancelled = "work_order.cancelled";

    /// <summary>The kinds of work that a failure leads to.</summary>
    private static readonly string[] RepairKeys = ["corrective", "emergency"];

    /// <param name="assetId">The asset.</param>
    /// <param name="withWork">Whether repairs count. Their number would give away work that a person may not see.</param>
    /// <param name="isPast">
    /// Whether an earlier moment is looked at. Then a cancelled repair counts until the day of its cancellation.
    /// </param>
    /// <param name="cancellationToken">Stops the reading.</param>
    internal async Task<RiskRecords> ReadAsync(
        Guid assetId, bool withWork, bool isPast, CancellationToken cancellationToken)
    {
        // A counter only rises, so its values say nothing without the difference. What a person reads by hand has no hours.
        var sensors = await context.Channels.AsNoTracking()
            .Where(row => row.IsActive && row.Source != ChannelSource.Manual && context.Meters.Any(
                meter => meter.Id == row.MeterId && meter.AssetId == assetId && meter.Kind != MeterKind.Counter))
            .OrderBy(row => row.Id).Select(row => new RiskRecords.Sensor(row.Id, row.Unit, row.CreatedAt))
            .ToListAsync(cancellationToken);
        var stops = await context.Downtimes.AsNoTracking().Where(row => row.AssetId == assetId)
            .Select(row => new { row.Id, row.IsPlanned, row.StartedAt, row.RecordedAt, row.WorkOrderId })
            .ToListAsync(cancellationToken);
        var corrections = await context.DowntimeCorrections.AsNoTracking()
            .Where(row => context.Downtimes.Any(stop => stop.Id == row.DowntimeId && stop.AssetId == assetId))
            .Select(row => new { row.DowntimeId, row.CorrectedAt, row.IsPlanned, row.StartedAt })
            .ToListAsync(cancellationToken);
        var before = corrections.ToLookup(
            row => row.DowntimeId, row => new RiskRecords.Correction(row.CorrectedAt, row.IsPlanned, row.StartedAt));
        return new(
            sensors,
            stops.ConvertAll(row => new RiskRecords.Downtime(
                row.Id, row.IsPlanned, row.StartedAt, row.RecordedAt, row.WorkOrderId, [.. before[row.Id]])),
            withWork ? await ReadRepairsAsync(assetId, isPast, cancellationToken) : []);
    }

    /// <summary>What the method sees at a moment.</summary>
    internal async Task<AssetPast> ReadPastAsync(
        RiskRecords records, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var until = RiskMethod.HourOf(at);
        var from = until.AddHours(-RiskMethod.RecentHours).AddDays(-RiskMethod.UsualDays);
        var sensors = new List<SensorHours>();
        foreach (var sensor in records.Sensors.Where(row => row.CreatedAt <= at))
        {
            sensors.Add(new(sensor.Id, sensor.Unit, await context.Database.SqlQuery<HourMean>(
                $"""
                SELECT date_trunc('hour', observed_at, 'UTC') AS "HourAt", avg(value)::double precision AS "Mean"
                FROM org.samples
                WHERE channel_id = {sensor.Id} AND observed_at >= {from} AND observed_at < {until}
                    AND received_at <= {at} AND quality <> 'Bad'
                GROUP BY 1
                """).ToListAsync(cancellationToken)));
        }

        var (failures, knownSince) = records.KnownAt(at);
        return new(sensors, failures, knownSince);
    }

    /// <summary>The repairs of an asset, without the work of a sensitive category.</summary>
    internal IQueryable<WorkOrder> Repairs(Guid assetId) => context.WorkOrders.AsNoTracking().Where(row =>
        row.AssetId == assetId
        && context.WorkTypes.Any(type => type.Id == row.WorkTypeId && RepairKeys.Contains(type.Key))
        && !context.RequestCategories.Any(category => category.Id == row.CategoryId && category.IsSensitive));

    private async Task<List<RiskRecords.Repair>> ReadRepairsAsync(
        Guid assetId, bool isPast, CancellationToken cancellationToken)
    {
        var repairs = await Repairs(assetId).Where(row => isPast || row.Status != WorkOrderStatus.Cancelled)
            .Select(row => new { row.Id, row.CreatedAt }).ToListAsync(cancellationToken);
        if (!isPast)
        {
            return repairs.ConvertAll(row => new RiskRecords.Repair(row.Id, row.CreatedAt, null));
        }

        var ids = repairs.ConvertAll(row => row.Id);
        var cancelled = await context.AuditEvents.AsNoTracking()
            .Where(row => row.Action == WorkCancelled && ids.Contains(row.SubjectId))
            .Select(row => new { row.SubjectId, row.OccurredAt }).ToListAsync(cancellationToken);
        var ends = cancelled.ToLookup(row => row.SubjectId, row => (DateTimeOffset?)row.OccurredAt);
        return repairs.ConvertAll(row => new RiskRecords.Repair(row.Id, row.CreatedAt, ends[row.Id].Min()));
    }
}
