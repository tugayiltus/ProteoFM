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

    // So many organizations can have a slow receiver before the messages of the others wait.
    private const int WebhookLoops = 4;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (outbound.Value.Paused)
        {
            LogPaused(logger);
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        await Task.WhenAll(
        [
            RunAsync(ProcessAndBeatAsync, stop),
            .. Enumerable.Range(0, WebhookLoops).Select(_ => RunAsync(processor.ProcessWebhookAsync, stop)),
        ]);
    }

    /// <summary>One loop that fails ends the others too, so the error ends the process as it does with a single loop.</summary>
    private async Task RunAsync(Func<CancellationToken, Task<int>> process, CancellationTokenSource stop)
    {
        try
        {
            await RepeatAsync(process, stop.Token);
        }
        catch
        {
            await stop.CancelAsync();
            throw;
        }
    }

    private async Task RepeatAsync(Func<CancellationToken, Task<int>> process, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = IdleDelay;
            try
            {
                if (await process(stoppingToken) > 0)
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

    /// <summary>Only this loop beats, because the others would hide that it is stuck.</summary>
    private async Task<int> ProcessAndBeatAsync(CancellationToken cancellationToken)
    {
        var count = await processor.ProcessBatchAsync(cancellationToken);
        await BeatAsync(cancellationToken);
        return count;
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
