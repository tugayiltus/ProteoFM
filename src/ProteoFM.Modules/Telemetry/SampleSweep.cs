using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Telemetry;

/// <summary>
/// Turns old samples into sums of a quarter of an hour, one day of one channel after the other, and deletes sums that are
/// over. Several workers can run it at once (ADR-0079).
/// </summary>
public sealed partial class SampleSweep(
    IServiceScopeFactory scopes, IOptions<TelemetryOptions> options, TimeProvider clock, ILogger<SampleSweep> logger)
{
    private const int MinutesOfASum = 15;
    private const int SumsOfADay = 24 * 60 / MinutesOfASum;

    /// <returns>The number of days with samples and of channels with sums that this run has handled.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken) =>
        await DueRecords.HandleAsync(FindOldAsync, SumAsync, Log, cancellationToken)
        + await DueRecords.HandleAsync(FindOverAsync, DeleteAsync, Log, cancellationToken);

    /// <summary>The beginning of the first day in UTC that is kept.</summary>
    private DateTimeOffset KeptFrom(int days) => new(clock.GetUtcNow().UtcDateTime.Date.AddDays(-days), TimeSpan.Zero);

    private void Log(DueRecord due, Exception error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);

    private async Task<List<DueRecord>> FindOldAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var end = KeptFrom(options.Value.KeepSamplesDays);
        return await context.Channels.IgnoreQueryFilters()
            .Where(row => !passed.Contains(row.Id) && context.Samples.IgnoreQueryFilters().Any(
                sample => sample.TenantId == row.TenantId && sample.ChannelId == row.Id && sample.ObservedAt < end))
            .OrderBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <summary>Sums the oldest day of a channel and deletes its samples in the same transaction.</summary>
    /// <returns>False when another worker is at this channel or was faster.</returns>
    private async Task<bool> SumAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var end = KeptFrom(options.Value.KeepSamplesDays);
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var isMine = await context.Database.SqlQuery<bool>(
                    $"""SELECT pg_try_advisory_xact_lock(hashtextextended({$"samples:{due.Id}"}, 0)) AS "Value" """)
                    .SingleAsync(token);
                var samples = context.Samples.Where(row => row.ChannelId == due.Id && row.ObservedAt < end);
                if (!isMine || await samples.MinAsync(row => (DateTimeOffset?)row.ObservedAt, token) is not { } oldest)
                {
                    return false;
                }

                var day = new DateTimeOffset(oldest.UtcDateTime.Date, TimeSpan.Zero);
                var next = day.AddDays(1);
                context.SampleSums.AddRange(await ReadSumsAsync(context, due, day, next, token));
                await context.SaveChangesAsync(token);
                await samples.Where(row => row.ObservedAt < next).ExecuteDeleteAsync(token);
                return true;
            },
            cancellationToken);
    }

    private static async Task<List<SampleSum>> ReadSumsAsync(
        ProteoDbContext context, DueRecord due, DateTimeOffset day, DateTimeOffset next, CancellationToken cancellationToken)
    {
        var place = await (
            from channel in context.Channels.AsNoTracking()
            join meter in context.Meters on channel.MeterId equals meter.Id
            where channel.Id == due.Id
            select new { Channel = channel, meter.Kind, meter.Unit, meter.IntervalDays }).SingleAsync(cancellationToken);
        var pause = place.Channel.LongestPause(place.IntervalDays);
        var isCounter = place.Kind is MeterKind.Counter;
        List<CounterReset> resets = isCounter ? await context.ReadResetsAsync([place.Channel.MeterId], cancellationToken) : [];
        var conversion = SampleUnits.Find(place.Channel.Quantity, place.Unit, place.Channel.Unit) ?? Conversion.None;
        var starts = Enumerable.Range(0, SumsOfADay + 1).Select(step => day.AddMinutes(step * MinutesOfASum)).ToList();
        var rows = await context.SumSamplesAsync(
            [new SumPeriod(0, due.Id, isCounter, pause, day, next)], [.. resets.ToEpochs(0, next + pause, conversion)], [],
            starts, cancellationToken);
        return
        [
            .. rows.Where(row => row.Slot is > 0 and <= SumsOfADay).Select(row => new SampleSum
            {
                TenantId = due.TenantId,
                ChannelId = due.Id,
                StartAt = starts[row.Slot - 1],
                Epoch = row.Epoch,
                FirstAt = row.FirstAt,
                FirstValue = row.FirstValue,
                LastAt = row.LastAt,
                LastValue = row.LastValue,
                Used = row.Used,
                UsedInGaps = row.UsedInGaps,
                GapSeconds = row.GapSeconds,
                Lowest = row.Lowest,
                Highest = row.Highest,
                Total = row.Total,
                Good = row.Good,
                Uncertain = row.Uncertain,
                Bad = row.Bad,
                Lower = row.Lower,
            }),
        ];
    }

    private async Task<List<DueRecord>> FindOverAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var end = KeptFrom(options.Value.KeepSumsDays);
        return await context.Channels.IgnoreQueryFilters()
            .Where(row => !passed.Contains(row.Id) && context.SampleSums.IgnoreQueryFilters().Any(
                sum => sum.TenantId == row.TenantId && sum.ChannelId == row.Id && sum.StartAt < end))
            .OrderBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    private async Task<bool> DeleteAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var end = KeptFrom(options.Value.KeepSumsDays);
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token => await context.SampleSums.Where(row => row.ChannelId == due.Id && row.StartAt < end)
                .ExecuteDeleteAsync(token) > 0,
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Old samples of channel {Id} could not be handled: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
