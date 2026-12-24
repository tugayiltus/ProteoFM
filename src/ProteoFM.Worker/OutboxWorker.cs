using System.Data.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Worker;

/// <summary>Delivers events as long as the process runs.</summary>
internal sealed partial class OutboxWorker(OutboxProcessor processor, TimeProvider clock, ILogger<OutboxWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan OutageDelay = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = IdleDelay;
            try
            {
                if (await processor.ProcessBatchAsync(stoppingToken) > 0)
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

    [LoggerMessage(LogLevel.Error, "The outbox could not be read. Trying again soon.")]
    private static partial void LogOutage(ILogger logger, Exception error);
}
