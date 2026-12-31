using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Telemetry;

/// <summary>
/// Opens an event when the values of a channel stop coming, and ends it when they come again. Several workers can run it at
/// once (ADR-0087).
/// </summary>
public sealed partial class ConnectionSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<ConnectionSweep> logger)
{
    /// <returns>The number of events that this run opened or ended.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        DueRecords.HandleAsync(
            FindAsync, HandleAsync,
            (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace), cancellationToken);

    /// <summary>
    /// The channels whose open event does not say what is true now. One without a sample that is kept has no answer, so it
    /// stays as it is.
    /// </summary>
    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        return await context.Database.SqlQuery<DueRecord>(
            $"""
            SELECT channel.tenant_id AS "TenantId", channel.id AS "Id"
            FROM org.channels AS channel
            CROSS JOIN LATERAL (
                SELECT max(sample.observed_at) AS observed_at FROM org.samples AS sample
                WHERE sample.tenant_id = channel.tenant_id AND sample.channel_id = channel.id) AS newest
            CROSS JOIN LATERAL (
                SELECT {clock.GetUtcNow()} - make_interval(secs => channel.expected_seconds * {Channel.Tolerance}) AS at) AS line
            WHERE channel.source <> 'Manual' AND channel.id <> ALL ({passed.ToArray()})
                AND EXISTS (
                    SELECT 1 FROM org.channel_outages AS outage
                    WHERE outage.tenant_id = channel.tenant_id AND outage.channel_id = channel.id
                        AND outage.ended_at IS NULL)
                <> (channel.is_active AND newest.observed_at < line.at AND coalesce(channel.reactivated_at < line.at, true))
            ORDER BY channel.id
            LIMIT {DueRecords.BatchSize}
            """).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker is at this channel or was faster.</returns>
    private async Task<bool> HandleAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var isMine = await context.Database.SqlQuery<bool>(
                    $"""SELECT pg_try_advisory_xact_lock(hashtextextended({$"connection:{due.Id}"}, 0)) AS "Value" """)
                    .SingleAsync(token);
                if (!isMine)
                {
                    return false;
                }

                var now = clock.GetUtcNow();
                var channel = await context.Channels.AsNoTracking().SingleAsync(row => row.Id == due.Id, token);
                var samples = context.Samples.Where(row => row.ChannelId == due.Id);
                var newest = await samples.MaxAsync(row => (DateTimeOffset?)row.ObservedAt, token);
                var pause = channel.LongestPause(intervalDays: 0);

                // The time in which the channel was off is no break of its connection.
                var isSilent = channel.IsActive && now - newest > pause && !(now - channel.ReactivatedAt <= pause);
                var open = await context.ChannelOutages
                    .SingleOrDefaultAsync(row => row.ChannelId == due.Id && row.EndedAt == null, token);
                if (isSilent == open is not null)
                {
                    return false;
                }

                if (open is not null)
                {
                    open.EndedAt = now;
                    open.NextSampleAt = await samples.Where(row => row.ObservedAt > open.LastSampleAt)
                        .MinAsync(row => (DateTimeOffset?)row.ObservedAt, token);
                }
                else if (newest is { } last)
                {
                    context.Add(new ChannelOutage
                    {
                        Id = Guid.CreateVersion7(),
                        TenantId = due.TenantId,
                        ChannelId = due.Id,
                        LastSampleAt = last,
                        OpenedAt = now,
                    });
                }

                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The connection of channel {ChannelId} could not be checked: {Error} {Trace}")]
    private static partial void LogFailure(ILogger logger, Guid channelId, string error, string? trace);
}
