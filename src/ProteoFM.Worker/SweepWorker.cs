using System.Data.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Worker;

/// <summary>Looks regularly for records whose time has come.</summary>
internal sealed partial class SweepWorker(
    DueSweep sweep, ReminderSweep reminders, RecurrenceSweep recurrences, TimeProvider clock,
    ILogger<SweepWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await sweep.RunAsync(stoppingToken) + await reminders.RunAsync(stoppingToken)
                    + await recurrences.RunAsync(stoppingToken) > 0)
                {
                    continue;
                }
            }
            catch (Exception error) when (error is DbException or InvalidOperationException { InnerException: DbException })
            {
                // The database can restart. What is due stays due.
                LogOutage(logger, error);
            }

            await Task.Delay(Interval, clock, stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Error, "Due records could not be read. Trying again soon.")]
    private static partial void LogOutage(ILogger logger, Exception error);
}
