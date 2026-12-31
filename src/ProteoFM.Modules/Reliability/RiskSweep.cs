using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Reliability;

/// <summary>
/// Looks at each asset once a day with <see cref="RiskMethod"/> and keeps one open observation of each kind. An
/// observation changes nothing else: no plan, no work, no state of the asset.
/// </summary>
public sealed partial class RiskSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RiskSweep> logger)
{
    private static readonly TimeSpan Pause = TimeSpan.FromDays(1);

    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        DueRecords.HandleAsync(FindAsync, CheckAsync, Log, cancellationToken);

    /// <summary>An open observation after a new look. Without enough data it stays open: a gap is not normal.</summary>
    public static void Update(AssetRisk risk, RiskAssessment result, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(risk);
        ArgumentNullException.ThrowIfNull(result);
        risk.CheckedAt = now;
        risk.Version++;
        if (result.IsSign)
        {
            (risk.Method, risk.MethodVersion) = (RiskMethod.Name, RiskMethod.Version);
            (risk.Confidence, risk.Reason) = (result.Confidence, result.Reason);
            (risk.HorizonDays, risk.Action) = (RiskMethod.HorizonDaysOf(result.Kind), result.Action);
            (risk.Factors, risk.Sources, risk.CountsWork) = (result.Factors, result.Sources, result.CountsWork);
        }
        else if (risk.Kind is RiskKind.ChannelAnomaly && result.Confidence is RiskConfidence.Insufficient
            && result.Reason is not RiskReason.NoSensor)
        {
            // A silent sensor says nothing, so what was seen before it is not over.
            (risk.Confidence, risk.Reason) = (RiskConfidence.Low, result.Reason);
            risk.Factors =
            [
                .. risk.Factors.Where(row => row.Kind is not RiskFactorKind.HoursWithoutValues),
                .. result.Factors.Where(row => row.Kind is RiskFactorKind.HoursWithoutValues),
            ];
        }
        else
        {
            risk.EndedAt = now;
        }
    }

    private static AssetRisk Open(DueRecord due, RiskAssessment result, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = due.TenantId,
        AssetId = due.Id,
        Kind = result.Kind,
        Method = RiskMethod.Name,
        MethodVersion = RiskMethod.Version,
        Confidence = result.Confidence,
        Reason = result.Reason,
        HorizonDays = RiskMethod.HorizonDaysOf(result.Kind),
        Action = result.Action,
        Factors = result.Factors,
        Sources = result.Sources,
        CountsWork = result.CountsWork,
        ObservedAt = now,
        CheckedAt = now,
    };

    private void Log(DueRecord due, Exception error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);

    /// <summary>Demo assets are not real. An asset out of use needs no attention.</summary>
    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var before = clock.GetUtcNow() - Pause;
        return await context.Assets.IgnoreQueryFilters()
            .Where(row => row.IsActive && row.SampleSetId == null && !passed.Contains(row.Id)
                && !context.AssetRiskChecks.IgnoreQueryFilters().Any(
                    check => check.TenantId == row.TenantId && check.AssetId == row.Id && check.CheckedAt > before))
            .OrderBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    private async Task<bool> CheckAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var history = scope.ServiceProvider.GetRequiredService<RiskHistory>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var isMine = await context.Database.SqlQuery<bool>(
                    $"""SELECT pg_try_advisory_xact_lock(hashtextextended({$"risks:{due.Id}"}, 0)) AS "Value" """)
                    .SingleAsync(token);
                var now = clock.GetUtcNow();
                var check = await context.AssetRiskChecks.SingleOrDefaultAsync(row => row.AssetId == due.Id, token);
                if (!isMine || check?.CheckedAt > now - Pause)
                {
                    return false;
                }

                if (check is null)
                {
                    context.Add(new AssetRiskCheck { TenantId = due.TenantId, AssetId = due.Id, CheckedAt = now });
                }
                else
                {
                    check.CheckedAt = now;
                }

                var records = await history.ReadAsync(due.Id, withWork: true, isPast: false, token);
                var past = await history.ReadPastAsync(records, now, token);
                var open = await context.AssetRisks.Where(row => row.AssetId == due.Id && row.EndedAt == null)
                    .ToListAsync(token);
                foreach (var kind in Enum.GetValues<RiskKind>())
                {
                    var result = RiskMethod.Assess(kind, past, now);
                    if (open.Find(row => row.Kind == kind) is { } risk)
                    {
                        Update(risk, result, now);
                    }
                    else if (result.IsSign)
                    {
                        context.Add(Open(due, result, now));
                    }
                }

                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The risks of asset {AssetId} could not be checked: {Error} {Trace}")]
    private static partial void LogFailure(ILogger logger, Guid assetId, string error, string? trace);
}
