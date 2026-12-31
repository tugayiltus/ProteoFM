using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Files;

namespace ProteoFM.Worker;

/// <summary>Checks new files and empties the object store. A slow scan holds up neither mails nor the clean-up.</summary>
internal sealed partial class FileWorker(
    FileScanSweep scans, FileCleanup cleanup, AnswerFileSweep answers, TranscriptSweep recordings, AnalysisSweep runs,
    TimeProvider clock, ILogger<FileWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LeftoverInterval = TimeSpan.FromDays(1);
    private static readonly TimeSpan AnswerInterval = TimeSpan.FromDays(1);
    private static readonly TimeSpan PauseAfterError = TimeSpan.FromMinutes(5);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(
        RepeatAsync(scans.RunAsync, Interval, stoppingToken),
        RepeatAsync(cleanup.RunAsync, Interval, stoppingToken),
        RepeatAsync(FindLeftoversAsync, LeftoverInterval, stoppingToken),
        RepeatAsync(answers.RunAsync, AnswerInterval, stoppingToken),
        RepeatAsync(recordings.RunAsync, AnswerInterval, stoppingToken),
        RepeatAsync(runs.RunAsync, AnswerInterval, stoppingToken));

    private async Task<int> FindLeftoversAsync(CancellationToken cancellationToken)
    {
        await cleanup.FindLeftoversAsync(cancellationToken);
        return 0;
    }

    private async Task RepeatAsync(
        Func<CancellationToken, Task<int>> run, TimeSpan pause, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await run(stoppingToken) == 0)
                {
                    await Task.Delay(pause, clock, stoppingToken);
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                // The database or the store can restart. What is due stays due, and the other loops go on.
                LogOutage(logger, error);
                await Task.Delay(pause < PauseAfterError ? pause : PauseAfterError, clock, stoppingToken);
            }
        }
    }

    [LoggerMessage(LogLevel.Error, "Files could not be processed. Trying again later.")]
    private static partial void LogOutage(ILogger logger, Exception error);
}
