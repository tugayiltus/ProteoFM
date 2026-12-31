using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

internal static class MeterQueries
{
    /// <summary>
    /// The lines of the history that count. A corrected one does not, and neither does one that waits for a planner or was
    /// refused by one.
    /// </summary>
    public static IQueryable<MeterReading> CountingReadings(this ProteoDbContext context, Guid meterId) =>
        context.CountingReadings().Where(row => row.MeterId == meterId);

    /// <summary>The same for all meters.</summary>
    public static IQueryable<MeterReading> CountingReadings(this ProteoDbContext context) =>
        context.MeterReadings.Where(row => !context.MeterReadings.Any(other => other.CorrectsId == row.Id)
            && (row.ReviewReason == null
                || context.MeasurementReviews.Any(review => review.ReadingId == row.Id && review.IsAccepted)));

    /// <summary>What the meters show now. One without a reading is left out.</summary>
    public static async Task<Dictionary<Guid, MeterValue>> ReadPresentAsync(
        this ProteoDbContext context, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await context.Meters.AsNoTracking().Where(row => ids.Contains(row.Id)).Select(meter => new
        {
            meter.Id,
            Present = context.MeterReadings
                .Where(row => row.MeterId == meter.Id && !context.MeterReadings.Any(other => other.CorrectsId == row.Id)
                    && (row.ReviewReason == null
                        || context.MeasurementReviews.Any(review => review.ReadingId == row.Id && review.IsAccepted)))
                .OrderByDescending(row => row.Epoch).ThenByDescending(row => row.ObservedAt)
                .ThenByDescending(row => meter.Kind == MeterKind.Counter ? row.Value : 0)
                .ThenByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id)
                .Select(row => new MeterValue(row.Value, row.ObservedAt)).FirstOrDefault(),
        }).ToListAsync(cancellationToken))
        .Where(row => row.Present is not null).ToDictionary(row => row.Id, row => row.Present!);

    /// <summary>Two readings of one meter wait for each other, and so do its other changes.</summary>
    /// <param name="context">The context.</param>
    /// <param name="meters">The meters that the person may change.</param>
    /// <param name="id">The meter.</param>
    /// <param name="version">The version that the person saw, or null when it does not matter.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    public static async Task<Meter> HoldAsync(
        this ProteoDbContext context, IQueryable<Meter> meters, Guid id, int? version, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync($"SELECT 1 FROM org.meters WHERE id = {id} FOR UPDATE", cancellationToken);
        var meter = await meters.AsTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return version is null || meter.Version == version
            ? meter : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    /// <summary>The work that asks for a reading needs an active type, and an active team of the site.</summary>
    public static async Task RequireReadersAsync(
        this ProteoDbContext context, MeterTerms terms, Guid facilityId, CancellationToken cancellationToken)
    {
        if (!await context.WorkTypes.AnyAsync(
            row => row.Id == terms.ReadingWorkTypeId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("readingWorkTypeId");
        }

        if (!await context.Teams.AnyAsync(
            row => row.Id == terms.ReadingTeamId && row.FacilityId == facilityId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("readingTeamId");
        }
    }

    /// <summary>
    /// The work of the sites in this scope, without the work of sensitive categories that others handle and of types outside
    /// the limit of the person.
    /// </summary>
    public static IQueryable<WorkOrder> SeenWork(this ProteoDbContext context, AccessScope scope, Guid userId)
    {
        var seesAll = scope.IsWholeOrganization;
        var sites = scope.FacilityIds ?? [];
        return context.WorkOrders.Where(row => seesAll || sites.Contains(row.FacilityId))
            .Within(context, userId);
    }

    /// <summary>The work during which somebody can still read a meter.</summary>
    public static IQueryable<WorkOrder> Unfinished(this IQueryable<WorkOrder> rows) => rows.Where(row =>
        row.Status != WorkOrderStatus.Closed && row.Status != WorkOrderStatus.Cancelled
        && row.Status != WorkOrderStatus.Rejected);

    /// <summary>
    /// The latest one first, by the time at which it was read. Two readings of one moment: the higher one of a counter,
    /// the one that was recorded last of a gauge.
    /// </summary>
    public static IOrderedQueryable<MeterReading> LatestFirst(this IQueryable<MeterReading> readings, MeterKind kind)
    {
        var byTime = readings.OrderByDescending(row => row.Epoch).ThenByDescending(row => row.ObservedAt);
        return (kind == MeterKind.Counter ? byTime.ThenByDescending(row => row.Value) : byTime)
            .ThenByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id);
    }

    public static Task<MeterReading?> FindPresentAsync(
        this ProteoDbContext context, Meter meter, CancellationToken cancellationToken) =>
        context.CountingReadings(meter.Id).AsNoTracking().LatestFirst(meter.Kind).FirstOrDefaultAsync(cancellationToken);

    public static async Task<MeterUse> ReadUseAsync(
        this ProteoDbContext context, Guid meterId, CancellationToken cancellationToken)
    {
        var rows = await context.CountingReadings(meterId).GroupBy(row => row.Epoch)
            .Select(group => new
            {
                Number = group.Key,
                Start = group.Min(row => row.Kind == MeterReadingKind.Reset ? row.Value : (decimal?)null),
                Last = group.Max(row => row.Value),
            }).ToListAsync(cancellationToken);
        return new MeterUse(rows.ConvertAll(row => new MeterEpoch(row.Number, row.Start ?? 0, row.Last)));
    }

    /// <summary>The crossings of the rules with the state of their work.</summary>
    public static async Task<ILookup<Guid, CrossingState>> ReadCrossingsAsync(
        this ProteoDbContext context, IReadOnlyCollection<Guid> ruleIds, CancellationToken cancellationToken) =>
        (await (
            from crossing in context.MeterCrossings
            join work in context.WorkOrders on crossing.WorkOrderId equals work.Id
            where ruleIds.Contains(crossing.RuleId)
            select new
            {
                crossing.RuleId,
                State = new CrossingState(
                    crossing.Period, crossing.CrossedAt, crossing.EndedAt, work.Id, work.Status, work.SubmittedAt),
            }).ToListAsync(cancellationToken)).ToLookup(row => row.RuleId, row => row.State);

    /// <summary>
    /// The counter when the maintenance was really finished: the last reading of the work itself, or the last one before
    /// the work was delivered.
    /// </summary>
    public static async Task<MeterReading?> FindAtCompletionAsync(
        this ProteoDbContext context, Meter meter, CrossingState done, CancellationToken cancellationToken) =>
        await context.CountingReadings(meter.Id).AsNoTracking().Where(row => row.WorkOrderId == done.WorkOrderId)
            .LatestFirst(meter.Kind).FirstOrDefaultAsync(cancellationToken)
        ?? await context.CountingReadings(meter.Id).AsNoTracking().Where(row => row.ObservedAt <= done.SubmittedAt)
            .LatestFirst(meter.Kind).FirstOrDefaultAsync(cancellationToken);

    /// <summary>The last maintenance of a rule by use, and the use at which the next one is due.</summary>
    public static async Task<MeterTarget> ReadTargetAsync(
        this ProteoDbContext context, Meter meter, MeterRule rule, MeterUse use, IReadOnlyCollection<CrossingState> crossings,
        CancellationToken cancellationToken)
    {
        var progress = MeterProgress.Of(rule.StartSetAt, crossings);
        var reading = progress.Done is { } done
            ? await context.FindAtCompletionAsync(meter, done, cancellationToken) : null;
        var (epoch, value) = reading is null
            ? (rule.StartEpoch, rule.StartValue ?? throw new InvalidOperationException("A rule by use has a start."))
            : (reading.Epoch, reading.Value);
        return new MeterTarget(
            progress, value, reading?.ObservedAt, progress.TargetAfter(use.TotalOf(epoch, value), rule.Threshold));
    }
}

/// <param name="Progress">Which maintenance is done, open or called off.</param>
/// <param name="LastValue">What the counter showed at the last maintenance.</param>
/// <param name="LastAt">When it was read. Null for a start that a planner named.</param>
/// <param name="Total">The use over all resets at which the next maintenance is due.</param>
internal sealed record MeterTarget(MeterProgress Progress, decimal LastValue, DateTimeOffset? LastAt, decimal Total);
