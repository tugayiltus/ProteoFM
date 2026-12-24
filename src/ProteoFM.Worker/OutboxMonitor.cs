using System.Data.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Worker;

/// <summary>Writes the state of the outbox to the log, as a warning when somebody has to look at it.</summary>
internal sealed partial class OutboxMonitor(
    OutboxProcessor processor, TimeProvider clock, ILogger<OutboxMonitor> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LongestLag = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                var status = await processor.GetStatusAsync(stoppingToken);
                var level = status.DeadLetters > 0 || status.Lag > LongestLag ? LogLevel.Warning : LogLevel.Information;
                LogStatus(logger, level, status.Waiting, (long)status.OldestAge.TotalSeconds,
                    (long)status.Lag.TotalSeconds, status.DeadLetters);
            }
            catch (Exception error) when (error is DbException or InvalidOperationException { InnerException: DbException })
            {
                LogUnknown(logger, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Message = "Outbox: {Waiting} waiting, oldest {OldestSeconds} s, late {LagSeconds} s, "
        + "{DeadLetters} without attempts left.")]
    private static partial void LogStatus(
        ILogger logger, LogLevel level, int waiting, long oldestSeconds, long lagSeconds, int deadLetters);

    [LoggerMessage(LogLevel.Warning, "The state of the outbox is unknown: {Error}.")]
    private static partial void LogUnknown(ILogger logger, string error);
}
