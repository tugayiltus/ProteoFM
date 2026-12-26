using System.Data.Common;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Files;

namespace ProteoFM.Worker;

/// <summary>Writes the state of the file checks to the log, as a warning when somebody has to look at it.</summary>
internal sealed partial class FileMonitor(
    FileStatusReader reader, TimeProvider clock, ILogger<FileMonitor> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);

    // New signatures come every day. After a week the scanner has no way to them.
    private static readonly TimeSpan OldestSignatures = TimeSpan.FromDays(7);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var status = await reader.ReadAsync(stoppingToken);
                var level = status.Failed > 0 || status.OldestAge > LongestWait ? LogLevel.Warning : LogLevel.Information;
                LogStatus(logger, level, status.Waiting, (long)status.OldestAge.TotalSeconds, status.Failed,
                    status.Refused, status.Deletions);
                if (!status.IsScannerTrusted)
                {
                    LogUntrusted(logger);
                }

                if (status.SignatureAge is not { } age)
                {
                    LogAway(logger);
                }
                else if (age > OldestSignatures)
                {
                    LogOldSignatures(logger, (int)age.TotalDays);
                }
            }
            catch (Exception error) when (error is DbException or InvalidOperationException { InnerException: DbException })
            {
                LogUnknown(logger, error.GetType().Name);
            }
        }
    }

    [LoggerMessage(Message = "Files: {Waiting} not checked yet, oldest {OldestSeconds} s, {Failed} of them failed, "
        + "{Refused} in quarantine, {Deletions} to delete.")]
    private static partial void LogStatus(
        ILogger logger, LogLevel level, int waiting, long oldestSeconds, int failed, int refused, int deletions);

    [LoggerMessage(LogLevel.Warning, "The file scanner does not answer. New files stay closed.")]
    private static partial void LogAway(ILogger logger);

    [LoggerMessage(LogLevel.Error, "The file scanner passes samples that it has to stop. All new files stay closed. "
        + "Check its settings.")]
    private static partial void LogUntrusted(ILogger logger);

    [LoggerMessage(LogLevel.Warning, "The signatures of the file scanner are {Days} days old. Check its updates.")]
    private static partial void LogOldSignatures(ILogger logger, int days);

    [LoggerMessage(LogLevel.Warning, "The state of the files is unknown: {Error}.")]
    private static partial void LogUnknown(ILogger logger, string error);
}
