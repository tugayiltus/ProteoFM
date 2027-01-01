using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <summary>An amount that is not known is left out. It is never taken as zero.</summary>
public sealed record NewProductionRecord(
    [property: JsonRequired] DateTimeOffset StartedAt, [property: JsonRequired] DateTimeOffset EndedAt,
    int? PlannedMinutes, decimal? Produced, decimal? Good, decimal? IdealPerHour, string Unit);

public sealed record ProductionWithdrawal([property: JsonRequired] int Version, string Reason);

public sealed record ProductionRecordItem(
    Guid Id, Guid AssetId, DateTimeOffset StartedAt, DateTimeOffset EndedAt, int? PlannedMinutes, decimal? Produced,
    decimal? Good, decimal? IdealPerHour, string Unit, string? RecordedBy, DateTimeOffset RecordedAt,
    DateTimeOffset? WithdrawnAt, string? WithdrawalReason, int Version);

/// <param name="Records">The number of records that began in the period.</param>
public sealed record AssetEffectiveness(
    AssetReference Asset, DateOnly From, DateOnly To, int Records, EffectivenessFigures Figures);

/// <summary>Keeps the production of assets and calculates their effectiveness from it.</summary>
public sealed class ProductionService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, MaintenanceNames names,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const int DefaultDays = 30;
    private const int LongestDays = 366;
    private const decimal LargestAmount = 1_000_000_000m;
    private static readonly TimeSpan LongestRecord = TimeSpan.FromDays(31);

    public Task<Page<ProductionRecordItem>> ListAsync(
        ActiveSession active, Guid assetId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var rows = context.ProductionRecords.AsNoTracking().Where(row => row.AssetId == asset.Id);
            var found = await rows.OrderByDescending(row => row.StartedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ProductionRecordItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ProductionRecordItem> CreateAsync(
        ActiveSession active, Guid assetId, NewProductionRecord request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var (start, end) = (DatabaseClock.ToStored(request.StartedAt), DatabaseClock.ToStored(request.EndedAt));
        Check(request, start, end);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            if (asset.SampleSetId is not null)
            {
                throw WorkOrderRefusals.SampleNotAllowed();
            }

            if (!asset.IsActive)
            {
                throw new RejectedException(RejectionKind.Conflict, "asset.inactive");
            }

            // The lock of the organization is held, so two entries for the same time cannot pass this together.
            if (await context.ProductionRecords.AnyAsync(
                row => row.AssetId == assetId && row.WithdrawnAt == null && row.StartedAt < end && row.EndedAt > start,
                token))
            {
                throw new RejectedException(RejectionKind.Conflict, "production.overlaps");
            }

            var record = new ProductionRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = assetId,
                StartedAt = start,
                EndedAt = end,
                PlannedMinutes = request.PlannedMinutes,
                Produced = request.Produced,
                Good = request.Good,
                IdealPerHour = request.IdealPerHour,
                Unit = request.Unit.Trim(),
                RecordedBy = active.UserId,
                RecordedAt = clock.GetUtcNow(),
            };
            context.Add(record);
            events.Audit("production_record.created", ProductionRecord.Subject, record.Id, active.UserId, new { assetId });
            return record;
        }, cancellationToken);
    }

    public Task<ProductionRecordItem> WithdrawAsync(
        ActiveSession active, Guid id, ProductionWithdrawal withdrawal, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(withdrawal);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", withdrawal.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var seen = assets.Within(scope);
            // What is seen is only read. Without AsTracking this row would be too, and its change would not be saved.
            var record = await context.ProductionRecords
                .Where(row => row.Id == id && seen.Any(asset => asset.Id == row.AssetId))
                .AsTracking().SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (record.Version != withdrawal.Version || record.WithdrawnAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            (record.WithdrawnAt, record.WithdrawnBy) = (clock.GetUtcNow(), active.UserId);
            record.WithdrawalReason = withdrawal.Reason.Trim();
            record.Version++;
            events.Audit("production_record.withdrawn", ProductionRecord.Subject, id, active.UserId);
            return record;
        }, cancellationToken);
    }

    public Task<AssetEffectiveness> ReadEffectivenessAsync(
        ActiveSession active, Guid assetId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var last = to ?? DateOnly.FromDateTime(now.UtcDateTime);
        if (last.DayNumber < LongestDays || last == DateOnly.MaxValue)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["to"] = ["invalid"] });
        }

        var first = from ?? last.AddDays(-DefaultDays);
        if (first > last || last.DayNumber - first.DayNumber > LongestDays)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["from"] = ["invalid"] });
        }

        var start = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = new DateTimeOffset(last.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return access.ExecuteAsync(active, Permission.ViewReports, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var records = await context.ProductionRecords.AsNoTracking()
                .Where(row => row.AssetId == assetId && row.WithdrawnAt == null && row.StartedAt >= start
                    && row.StartedAt < end)
                .ToListAsync(token);
            var until = records.Count == 0 ? end : records.Max(row => row.EndedAt);
            var stops = await context.Downtimes.AsNoTracking()
                .Where(row => row.AssetId == assetId && !row.IsPlanned && row.StartedAt < until
                    && (row.EndedAt == null || row.EndedAt > start))
                .Select(row => new { row.StartedAt, EndedAt = row.EndedAt ?? now }).ToListAsync(token);
            var figures = EffectivenessMethod.Calculate(records.ConvertAll(row => new ProductionTime(
                row.PlannedMinutes, row.Produced, row.Good, row.IdealPerHour, row.Unit,
                stops.Sum(stop => MinutesOf(
                    stop.StartedAt > row.StartedAt ? stop.StartedAt : row.StartedAt,
                    stop.EndedAt < row.EndedAt ? stop.EndedAt : row.EndedAt)))));
            return new AssetEffectiveness(
                new(asset.Id, asset.Code, asset.Name, asset.SampleSetId is not null), first, last, records.Count,
                figures);
        }, cancellationToken);
    }

    private static double MinutesOf(DateTimeOffset start, DateTimeOffset end) =>
        Math.Max(0, (end - start).TotalMinutes);

    private void Check(NewProductionRecord request, DateTimeOffset start, DateTimeOffset end)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("unit", request.Unit, Lengths.Code);
        if (end <= start || end - start > LongestRecord || end > clock.GetUtcNow())
        {
            errors["endedAt"] = ["invalid"];
        }
        else if (request.PlannedMinutes is { } planned && (planned <= 0 || planned > (end - start).TotalMinutes))
        {
            errors["plannedMinutes"] = ["invalid"];
        }

        if (request.Produced is < 0 or > LargestAmount)
        {
            errors["produced"] = ["invalid"];
        }

        if (request.Good is < 0 or > LargestAmount || request.Good > request.Produced)
        {
            errors["good"] = ["invalid"];
        }

        if (request.IdealPerHour is <= 0 or > LargestAmount)
        {
            errors["idealPerHour"] = ["invalid"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private Task<ProductionRecordItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection,
        Func<AccessScope, CancellationToken, Task<ProductionRecord>> write, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var record = await write(await access.LockAsync(active, Permission.ManageAssets, token), token);
            idempotency.Complete(key, $"{collection}/{record.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync([record], token))[0];
        }, cancellationToken);

    private async Task<List<ProductionRecordItem>> DescribeAsync(
        List<ProductionRecord> rows, CancellationToken cancellationToken)
    {
        var users = await names.ReadUsersAsync(rows.Select(row => (Guid?)row.RecordedBy), cancellationToken);
        return rows.ConvertAll(row => new ProductionRecordItem(
            row.Id, row.AssetId, row.StartedAt, row.EndedAt, row.PlannedMinutes, row.Produced, row.Good,
            row.IdealPerHour, row.Unit, users.GetValueOrDefault(row.RecordedBy), row.RecordedAt, row.WithdrawnAt,
            row.WithdrawalReason, row.Version));
    }
}
