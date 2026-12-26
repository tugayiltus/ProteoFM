using System.Data.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Worker;

/// <summary>Delivers events as long as the process runs.</summary>
internal sealed partial class OutboxWorker(
    OutboxProcessor processor, TimeProvider clock, IOptions<WorkerOptions> options, IOptions<OutboundOptions> outbound,
    ILogger<OutboxWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan OutageDelay = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (outbound.Value.Paused)
        {
            LogPaused(logger);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = IdleDelay;
            try
            {
                var count = await processor.ProcessBatchAsync(stoppingToken);
                await BeatAsync(stoppingToken);
                if (count > 0)
                {
                    continue;
                }
            }
            catch (Exception error) when (error is DbException or InvalidOperationException { InnerException: DbException })
            {
                // The database can restart. Events stay in it, so waiting loses nothing.
                LogOutage(logger, error);
                delay = OutageDelay;
            }

            await Task.Delay(delay, clock, stoppingToken);
        }
    }

    private async Task BeatAsync(CancellationToken cancellationToken)
    {
        if (options.Value.HeartbeatPath is { } path)
        {
            await File.WriteAllTextAsync(path, clock.GetUtcNow().ToString("O"), cancellationToken);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Outbound:Paused is set. Mail waits in the outbox and no identity provider is asked.")]
    private static partial void LogPaused(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The outbox could not be read. Trying again soon.")]
    private static partial void LogOutage(ILogger logger, Exception error);
}
