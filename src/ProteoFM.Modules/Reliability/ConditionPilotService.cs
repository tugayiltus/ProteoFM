using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Telemetry;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <param name="ChannelId">The channel. It belongs to the machine and is no counter and no reading by hand.</param>
/// <param name="From">The first day. All days are those of UTC.</param>
/// <param name="To">The last day. It has to be over.</param>
public sealed record NewConditionPilot(
    [property: JsonRequired] Guid ChannelId, [property: JsonRequired] DateOnly From, [property: JsonRequired] DateOnly To)
{
    public const int LongestDays = 730;

    internal void Check(DateOnly today)
    {
        var errors = new Dictionary<string, string[]>();
        if (To >= today)
        {
            errors["to"] = ["invalid"];
        }

        if (From > To || To.DayNumber - From.DayNumber >= LongestDays)
        {
            errors["from"] = ["invalid"];
        }

        RejectedException.ThrowIfAny(errors);
    }
}

/// <param name="Unit">The unit of all values of the run.</param>
public sealed record PilotChannel(Guid Id, string Name, string Unit);

/// <param name="Channel">The channel whose signal was looked at. A missing signal in the result is one of this channel.</param>
/// <param name="From">The first day.</param>
/// <param name="To">The last day.</param>
/// <param name="WindowHours">The hours before a failure that were compared.</param>
/// <param name="HorizonDays">A warning is right when a failure follows within these days.</param>
/// <param name="IsWithoutRepairs">
/// Some work behind the downtimes was hidden from the person who started the run, so the ends of repairs are not complete.
/// </param>
/// <param name="Result">What came out.</param>
public sealed record ConditionPilotItem(
    Guid Id, AssetReference Asset, PilotChannel Channel, DateOnly From, DateOnly To, string Method, int MethodVersion,
    int WindowHours, int HorizonDays, bool IsWithoutRepairs, PilotResult Result, string? CreatedBy,
    DateTimeOffset CreatedAt);

/// <summary>Starts runs of the method on the history of one machine and shows them.</summary>
public sealed class ConditionPilotService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, WorkOrderReader work, MaintenanceNames names,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const int DecimalsOfMean = 6;

    public Task<Page<ConditionPilotItem>> ListAsync(
        ActiveSession active, Guid assetId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var rows = await VisibleAsync(asset, active, token);
            var found = await DescribeAsync(
                rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Skip(page.Offset)
                    .Take(page.Size),
                asset, token);
            return new Page<ConditionPilotItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ConditionPilotItem> ReadAsync(
        ActiveSession active, Guid assetId, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var rows = await VisibleAsync(asset, active, token);
            var found = await DescribeAsync(rows.Where(row => row.Id == id), asset, token);
            return found.Count == 1 ? found[0] : throw NotFound();
        }, cancellationToken);
    }

    public async Task<ConditionPilotItem> CreateAsync(
        ActiveSession active, Guid assetId, NewConditionPilot request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var id = await access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageWorkOrders, token);
            var asset = await assets.FindAsync(scope, assetId, token);
            var now = clock.GetUtcNow();
            request.Check(DateOnly.FromDateTime(now.UtcDateTime));
            if (asset.SampleSetId is not null)
            {
                throw WorkOrderRefusals.SampleNotAllowed();
            }

            var pilot = await RunAsync(asset, request, active, now, token);
            context.Add(pilot);
            events.Audit(
                "condition_pilot.created", ConditionPilot.Subject, pilot.Id, active.UserId,
                new { assetId, channelId = pilot.ChannelId });
            idempotency.Complete(key, $"{collection}/{pilot.Id}");

            // The same run again, also one that another person starts at the same moment, is there already.
            await context.SaveOrRejectAsync("condition_pilot.exists", token);
            return pilot.Id;
        }, cancellationToken);
        return await ReadAsync(active, assetId, id, cancellationToken);
    }

    private async Task<ConditionPilot> RunAsync(
        Asset asset, NewConditionPilot request, ActiveSession active, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var channel = await context.Channels.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == request.ChannelId, cancellationToken)
            ?? throw NotFound();
        var meter = await context.Meters.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == channel.MeterId && row.AssetId == asset.Id, cancellationToken)
            ?? throw NotFound();
        if (channel.Source is ChannelSource.Manual || meter.Kind is MeterKind.Counter)
        {
            // A counter only rises, and between two readings by hand nobody knows the value.
            throw new RejectedException(RejectionKind.Conflict, "condition_pilot.no_signal");
        }

        var until = request.To.AddDays(1);
        var (from, end) = (StartOf(request.From), StartOf(until));
        var (stops, workIds, isWithoutRepairs) = await ReadStopsAsync(asset.Id, from, end, active, cancellationToken);
        var limits = await context.MeasurementLimits.AsNoTracking()
            .Where(row => row.MeterId == meter.Id && row.ValidFrom < end)
            .OrderBy(row => row.ValidFrom).ThenBy(row => row.Number)
            .Select(row => new PilotLimit(row.ValidFrom, row.Operator, row.Lower, row.Upper))
            .ToListAsync(cancellationToken);
        var inputs = new PilotInputs(
            request.From, until, await ReadHoursAsync(channel, meter.Unit, from, end, cancellationToken), stops, limits);
        return new ConditionPilot
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            ChannelId = channel.Id,
            FromDay = request.From,
            ToDay = request.To,
            Method = PilotMethod.Name,
            MethodVersion = PilotMethod.Version,
            Unit = meter.Unit,
            Inputs = inputs,
            InputHash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { inputs, workIds })),
            Result = PilotMethod.Judge(inputs),
            WorkIds = workIds,
            IsWithoutRepairs = isWithoutRepairs,
            CreatedBy = active.UserId,
            CreatedAt = now,
        };
    }

    /// <summary>
    /// The stops of the machine, each until its end and until its repair was delivered. Only a stop that somebody recorded
    /// counts: missing values never are one. Work of a sensitive category never counts.
    /// </summary>
    private async Task<(List<PilotStop> Stops, List<Guid> WorkIds, bool IsWithoutRepairs)> ReadStopsAsync(
        Guid assetId, DateTimeOffset from, DateTimeOffset end, ActiveSession active, CancellationToken cancellationToken)
    {
        var downtimes = await context.Downtimes.AsNoTracking()
            .Where(row => row.AssetId == assetId && row.StartedAt < end).OrderBy(row => row.StartedAt).ThenBy(row => row.Id)
            .Select(row => new { row.IsPlanned, row.StartedAt, row.EndedAt, row.WorkOrderId })
            .ToListAsync(cancellationToken);
        var ids = downtimes.Select(row => row.WorkOrderId).OfType<Guid>().Distinct().ToList();
        var seen = await (await VisibleWorkAsync(ids, active, cancellationToken))
            .Select(row => new { row.Id, row.Status, row.SubmittedAt, row.ClosedAt })
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var stops = new List<PilotStop>();
        var workIds = new SortedSet<Guid>();
        foreach (var row in downtimes)
        {
            var normalFrom = row.EndedAt;
            var repair = row.WorkOrderId is { } id ? seen.GetValueOrDefault(id) : null;
            if (repair is { Status: not (WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected) })
            {
                normalFrom = repair.Status is WorkOrderStatus.PendingReview or WorkOrderStatus.Closed
                    ? LaterOf(row.EndedAt, repair.SubmittedAt ?? repair.ClosedAt)
                    : null;
            }

            if (normalFrom is null || normalFrom > from)
            {
                // What comes after the period is not part of it, so the same period gives the same inputs later on.
                stops.Add(new(!row.IsPlanned, row.StartedAt, normalFrom < end ? normalFrom : null));
                if (repair is not null)
                {
                    workIds.Add(repair.Id);
                }
            }
        }

        return (stops, [.. workIds], await NotSensitive(ids).CountAsync(cancellationToken) > seen.Count);
    }

    private IQueryable<WorkOrder> NotSensitive(List<Guid> ids) =>
        context.WorkOrders.AsNoTracking().Where(row => ids.Contains(row.Id)
            && !context.RequestCategories.Any(category => category.Id == row.CategoryId && category.IsSensitive));

    /// <summary>
    /// Those of the works whose end a person may know. A person with limits by type gets none, and nobody gets work of a
    /// sensitive category here.
    /// </summary>
    private async Task<IQueryable<WorkOrder>> VisibleWorkAsync(
        List<Guid> ids, ActiveSession active, CancellationToken cancellationToken)
    {
        var grants = await context.HoldGrantsAsync(active, cancellationToken);
        var isLimited = await context.ReadLimitsAsync(active.UserId, cancellationToken) is not null;
        var known = NotSensitive(ids);
        return work.VisibleOrNone(grants, active.UserId).AsNoTracking()
            .Where(row => !isLimited && known.Any(other => other.Id == row.Id));
    }

    /// <summary>Null when one of them is still open.</summary>
    private static DateTimeOffset? LaterOf(DateTimeOffset? end, DateTimeOffset? delivered) =>
        end is null || delivered is null ? null : end > delivered ? end : delivered;

    /// <summary>
    /// The values of each hour, from the samples and from the sums that old ones become. Only the time counts in which the
    /// sensor was at this machine.
    /// </summary>
    private async Task<List<PilotHour>> ReadHoursAsync(
        Channel channel, string unit, DateTimeOffset from, DateTimeOffset end, CancellationToken cancellationToken)
    {
        var first = channel.InstalledAt > from ? channel.InstalledAt.Value : from;
        var last = channel.RemovedAt < end ? channel.RemovedAt.Value : end;
        var rows = await context.Database.SqlQuery<HourValues>(
            $"""
            SELECT date_trunc('hour', part.at, 'UTC') AS "HourAt",
                (sum(part.total) / sum(part.amount))::double precision AS "Mean",
                min(part.lowest) AS "Lowest", max(part.highest) AS "Highest"
            FROM (
                SELECT observed_at AS at, value AS total, 1::bigint AS amount, value AS lowest, value AS highest
                FROM org.samples
                WHERE channel_id = {channel.Id} AND observed_at >= {first} AND observed_at < {last} AND quality <> 'Bad'
                UNION ALL
                SELECT start_at, total, good + uncertain, lowest, highest
                FROM org.sample_sums
                WHERE channel_id = {channel.Id} AND start_at >= {from} AND start_at >= {first} - interval '1 hour'
                    AND start_at < {last} AND good + uncertain > 0
            ) AS part
            GROUP BY 1
            """).ToDictionaryAsync(row => row.HourAt, cancellationToken);
        var conversion = SampleUnits.Of(channel, unit);
        return
        [
            .. Enumerable.Range(0, (int)(end - from).TotalHours).Select(hour =>
                rows.TryGetValue(from.AddHours(hour), out var values)
                    ? new PilotHour(
                        Math.Round(
                            (values.Mean * (double)conversion.Factor) + (double)conversion.Shift, DecimalsOfMean),
                        (double)conversion.ForMeter(values.Lowest), (double)conversion.ForMeter(values.Highest))
                    : default),
        ];
    }

    /// <summary>
    /// The runs of a machine. One that rests on the end of a repair would give away work that a person may not see, so only
    /// a person who may see each of these works sees it. The work can be one of another site, where the machine was before.
    /// Work that is gone or has become sensitive since hides the run too.
    /// </summary>
    private async Task<IQueryable<ConditionPilot>> VisibleAsync(
        Asset asset, ActiveSession active, CancellationToken cancellationToken)
    {
        var rows = context.ConditionPilots.AsNoTracking().Where(row => context.Channels.Any(channel =>
            channel.Id == row.ChannelId
            && context.Meters.Any(meter => meter.Id == channel.MeterId && meter.AssetId == asset.Id)));
        var resting = await rows.Where(row => row.WorkIds.Count > 0).Select(row => new { row.Id, row.WorkIds })
            .ToListAsync(cancellationToken);
        var ids = resting.SelectMany(row => row.WorkIds).Distinct().ToList();
        var visible = await (await VisibleWorkAsync(ids, active, cancellationToken)).Select(row => row.Id)
            .ToHashSetAsync(cancellationToken);
        var hidden = resting.Where(row => !row.WorkIds.TrueForAll(visible.Contains)).Select(row => row.Id).ToList();
        return rows.Where(row => !hidden.Contains(row.Id));
    }

    private async Task<List<ConditionPilotItem>> DescribeAsync(
        IQueryable<ConditionPilot> found, Asset asset, CancellationToken cancellationToken)
    {
        // The inputs are large and nobody asks for them here.
        var rows = await found.Select(row => new
        {
            row.Id,
            row.ChannelId,
            ChannelName = context.Channels.Where(channel => channel.Id == row.ChannelId).Select(channel => channel.Name).Single(),
            row.Unit,
            row.FromDay,
            row.ToDay,
            row.Method,
            row.MethodVersion,
            row.IsWithoutRepairs,
            row.Result,
            row.CreatedBy,
            row.CreatedAt,
        }).ToListAsync(cancellationToken);
        var users = await names.ReadUsersAsync(rows.Select(row => (Guid?)row.CreatedBy), cancellationToken);
        return rows.ConvertAll(row => new ConditionPilotItem(
            row.Id, new(asset.Id, asset.Code, asset.Name, asset.SampleSetId is not null),
            new(row.ChannelId, row.ChannelName, row.Unit), row.FromDay, row.ToDay, row.Method, row.MethodVersion,
            PilotMethod.WindowHours, PilotMethod.HorizonDays, row.IsWithoutRepairs, row.Result,
            users.GetValueOrDefault(row.CreatedBy), row.CreatedAt));
    }

    private static DateTimeOffset StartOf(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private sealed record HourValues(DateTimeOffset HourAt, double Mean, decimal Lowest, decimal Highest);
}
