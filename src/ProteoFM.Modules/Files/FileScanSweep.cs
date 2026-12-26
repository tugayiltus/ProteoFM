using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Hands waiting files to the scanner. Several workers can run it at once: a file is taken for a limited time before
/// the scan, and a result counts only while that try is the last one. A worker that stops in the middle leaves the file
/// closed, and the next one takes it after that time.
/// </summary>
public sealed partial class FileScanSweep(
    IServiceScopeFactory scopes, IFileScanner scanner, ScannerProof proof, IObjectStorage storage,
    IOptions<ScannerOptions> options, TimeProvider clock, ILogger<FileScanSweep> logger)
{
    public const string Subject = "file";
    private const int BatchSize = 20;
    private const int LongestFinding = 200;

    // Longer than the downloads and the scans of a content and its preview can take, so that nobody else starts while this try is still running.
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LongestTrust = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);

    /// <returns>The number of files with a result. Zero when nothing is due, or nothing can be checked now.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        DateTimeOffset? provenAt = null;
        foreach (var file in await FindAsync(cancellationToken))
        {
            if (!await TakeAsync(file, cancellationToken))
            {
                continue;
            }

            ScanResult result;
            try
            {
                // Before the first file of each run, after every failure and after a while: the scanner may be another one now.
                if (provenAt is null || clock.GetUtcNow() - provenAt > LongestTrust)
                {
                    provenAt = null;
                    await proof.ProveAsync(cancellationToken);
                    provenAt = clock.GetUtcNow();
                }

                result = await ScanAsync(file, cancellationToken);
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested
                && error is ScanFailedException or RejectedException)
            {
                LogFailure(logger, file.Id, file.Attempts + 1, error.Message);
                await PostponeAsync(file, cancellationToken);
                if (error is RejectedException || provenAt is null)
                {
                    // The store or the scanner is away. The other files would only collect longer pauses.
                    return count;
                }

                provenAt = null;
                continue;
            }

            await SaveResultAsync(file, result, cancellationToken);
            count++;
        }

        return count;
    }

    /// <summary>New files go before the ones that are repeated or older, because somebody is waiting for them.</summary>
    private async Task<List<DueFile>> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<ProteoDbContext>().Files.IgnoreQueryFilters()
            .Where(row => row.ActionDueAt <= now
                && (row.ScanState == FileScanState.Waiting || row.ScanState == FileScanState.Failed))
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Take(BatchSize)
            .Select(row => new DueFile(row.TenantId, row.Id, row.ScanAttempts, row.Size, row.CreatedBy,
                FileKinds.Images.Contains(row.ContentType), row.PreviewSize))
            .ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker was faster, or the file is gone.</returns>
    private Task<bool> TakeAsync(DueFile file, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return InTenantAsync(file, async (services, token) =>
            await services.GetRequiredService<ProteoDbContext>().Files
                .Where(row => row.Id == file.Id && row.ScanAttempts == file.Attempts && row.ActionDueAt <= now
                    && (row.ScanState == FileScanState.Waiting || row.ScanState == FileScanState.Failed))
                .ExecuteUpdateAsync(
                    row => row.SetProperty(item => item.ScanAttempts, file.Attempts + 1)
                        .SetProperty(item => item.ActionDueAt, now + Lease),
                    token) == 1, cancellationToken);
    }

    /// <summary>A file is as good as the worse one of its content and its preview. Both came from the image service.</summary>
    private async Task<ScanResult> ScanAsync(DueFile file, CancellationToken cancellationToken)
    {
        var content = await ScanAsync(FileService.KeyOf(file.TenantId, file.Id), file.Size, cancellationToken);
        if (!file.HasPreview || content.State == FileScanState.Refused)
        {
            return content;
        }

        var preview = await ScanAsync(
            FileService.ThumbnailKeyOf(file.TenantId, file.Id), file.PreviewSize, cancellationToken);
        return preview.State == FileScanState.Refused || content.State == FileScanState.Clean ? preview : content;
    }

    /// <param name="key">What to read from the object store.</param>
    /// <param name="size">Nothing for a preview from before its size was written down.</param>
    /// <param name="cancellationToken">Ends the scan.</param>
    private async Task<ScanResult> ScanAsync(string key, long? size, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();
        await using (var stored = await storage.OpenAsync(key, cancellationToken)
            ?? throw new ScanFailedException("The content is missing in the object store."))
        {
            try
            {
                await stored.CopyToAsync(content, cancellationToken);
            }
            catch (IOException error)
            {
                throw new ScanFailedException("The content could not be read to its end.", error);
            }
        }

        // A part of a file can be clean while the rest is not.
        if (content.Length == 0 || (size is not null && content.Length != size))
        {
            throw new ScanFailedException("The stored content has another size than its record.");
        }

        content.Position = 0;
        return await scanner.ScanAsync(content, cancellationToken);
    }

    private Task<int> PostponeAsync(DueFile file, CancellationToken cancellationToken)
    {
        var next = clock.GetUtcNow() + Retry.GetPause(file.Attempts + 1, FirstPause, LongestPause);
        return InTenantAsync(file, (services, token) => TakenBy(services, file).ExecuteUpdateAsync(
            row => row.SetProperty(item => item.ScanState, FileScanState.Failed)
                .SetProperty(item => item.ActionDueAt, next),
            token), cancellationToken);
    }

    private Task<bool> SaveResultAsync(DueFile file, ScanResult result, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        DateTimeOffset? end = result.State == FileScanState.Refused ? now.AddDays(options.Value.QuarantineDays) : null;
        return InTenantAsync(file, async (services, token) =>
        {
            var isSaved = await TakenBy(services, file).ExecuteUpdateAsync(
                row => row.SetProperty(item => item.ScanState, result.State)
                    .SetProperty(item => item.ActionDueAt, end)
                    .SetProperty(item => item.ScannedAt, now),
                token) == 1;
            if (isSaved && result.Finding is { } finding)
            {
                var isRefused = result.State == FileScanState.Refused;
                services.GetRequiredService<EventRecorder>().Audit(
                    isRefused ? "file.refused" : "file.uncheckable", Subject, file.Id, actorUserId: null,
                    new { finding = finding.Length > LongestFinding ? finding[..LongestFinding] : finding });
                services.GetRequiredService<Notifier>().NotifyFileClosed(
                    file.Id, file.CreatedBy, isRefused ? NotificationKind.FileRefused : NotificationKind.FileUncheckable);
                await services.GetRequiredService<ProteoDbContext>().SaveChangesAsync(token);
            }

            return isSaved;
        }, cancellationToken);
    }

    /// <summary>The file, as long as nobody has taken it after this try.</summary>
    private static IQueryable<StoredFile> TakenBy(IServiceProvider services, DueFile file) =>
        services.GetRequiredService<ProteoDbContext>().Files
            .Where(row => row.Id == file.Id && row.ScanAttempts == file.Attempts + 1
                && (row.ScanState == FileScanState.Waiting || row.ScanState == FileScanState.Failed));

    private async Task<T> InTenantAsync<T>(
        DueFile file, Func<IServiceProvider, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(file.TenantId, null), token => work(scope.ServiceProvider, token), cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "File {Id} could not be checked at attempt {Attempt} and stays closed: {Reason}")]
    private static partial void LogFailure(ILogger logger, Guid id, int attempt, string reason);

    private sealed record DueFile(Guid TenantId, Guid Id, int Attempts, long Size, Guid CreatedBy, bool HasPreview, long? PreviewSize);
}
