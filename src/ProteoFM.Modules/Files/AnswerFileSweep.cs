using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Deletes the files for requests and messages that nobody has sent within a day. The next upload of the same person does it
/// too, but not everybody comes back. Several workers can run it at once.
/// </summary>
public sealed partial class AnswerFileSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<AnswerFileSweep> logger)
{
    private const int BatchSize = 100;

    /// <returns>The number of deleted files. Zero when nothing is left to do.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var tenant in (await FindAsync(cancellationToken)).GroupBy(file => file.TenantId, file => file.Id))
        {
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            count += await services.GetRequiredService<ITenantSession>().ExecuteAsync(
                new TenantScope(tenant.Key, null), async token =>
                {
                    var context = services.GetRequiredService<ProteoDbContext>();
                    var removed = await context.RemoveUnusedAnswersAsync(
                        services.GetRequiredService<EventRecorder>(), [.. tenant], token);
                    await context.SaveChangesAsync(token);
                    return removed;
                }, cancellationToken);
        }

        if (count > 0)
        {
            LogRemoved(logger, count);
        }

        return count;
    }

    private async Task<List<WaitingFile>> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var oldest = clock.GetUtcNow() - UnusedAnswerFiles.Lifetime;
        return await scope.ServiceProvider.GetRequiredService<ProteoDbContext>().Files.IgnoreQueryFilters()
            .Where(row => (row.Purpose == FilePurpose.Answer || row.Purpose == FilePurpose.MessageDraft)
                && row.CreatedAt < oldest)
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new WaitingFile(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Information, "Removed {Count} files of requests and messages that were not sent.")]
    private static partial void LogRemoved(ILogger logger, int count);

    private sealed record WaitingFile(Guid TenantId, Guid Id);
}
