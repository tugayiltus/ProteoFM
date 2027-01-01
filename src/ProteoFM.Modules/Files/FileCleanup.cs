using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Empties the object store of what no file has any more. Every deletion is written down first and struck off after the
/// store has confirmed it, so a stop at any point only repeats a step. Several workers can run it at once.
/// </summary>
public sealed partial class FileCleanup(
    IServiceScopeFactory scopes, IObjectStorage storage, TimeProvider clock, ILogger<FileCleanup> logger)
{
    /// <summary>An upload stores its content before its record, so a young object may still get one.</summary>
    public static readonly TimeSpan YoungestLeftover = TimeSpan.FromHours(24);

    /// <summary>After a database is restored, the records of newer objects are missing. This leaves time to notice it.</summary>
    public static readonly TimeSpan LeftoverGrace = TimeSpan.FromDays(7);

    private const int BatchSize = 100;

    // The first pause is longer than the attempts of the store can take, so nobody else starts meanwhile.
    private static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan LongestPause = TimeSpan.FromHours(1);

    /// <returns>The number of files that are finished: out of quarantine, or out of the store.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var file in await FindAsync(
            context => context.Files.Where(row => row.ScanState == FileScanState.Refused
                    && row.ActionDueAt <= clock.GetUtcNow())
                .OrderBy(row => row.ActionDueAt).ThenBy(row => row.Id)
                .Select(row => new DueFile(row.TenantId, row.Id, 0)),
            cancellationToken))
        {
            count += await EndQuarantineAsync(file, cancellationToken) ? 1 : 0;
        }

        foreach (var file in await FindAsync(
            context => context.FileDeletions.Where(row => row.DueAt <= clock.GetUtcNow())
                .OrderBy(row => row.DueAt).ThenBy(row => row.FileId)
                .Select(row => new DueFile(row.TenantId, row.FileId, row.Attempts)),
            cancellationToken))
        {
            try
            {
                count += await DeleteAsync(file, cancellationToken) ? 1 : 0;
            }
            catch (RejectedException error) when (!cancellationToken.IsCancellationRequested)
            {
                // The store has logged its outage. The row stays, and the others wait for the store too.
                LogPostponed(logger, file.Id, file.Attempts + 1, error.Message);
                break;
            }
        }

        return count;
    }

    /// <summary>Writes down the objects that have no record, for example after a crash in the middle of an upload.</summary>
    /// <returns>The number of files that were not known before.</returns>
    public async Task<int> FindLeftoversAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        string? position = null;
        do
        {
            var page = await storage.ListAsync(position, cancellationToken);
            position = page.Next;
            var latest = clock.GetUtcNow() - YoungestLeftover;
            foreach (var tenant in page.Objects.Where(item => item.ChangedAt < latest).Select(item => ReadKey(item.Key))
                .OfType<(Guid TenantId, Guid FileId)>().Distinct().GroupBy(key => key.TenantId, key => key.FileId))
            {
                count += await WriteDownAsync(tenant.Key, [.. tenant], cancellationToken);
            }
        }
        while (position is not null);

        if (count > 0)
        {
            LogLeftovers(logger, count);
        }

        return count;
    }

    /// <summary>Runs inside the transaction that ends the record. A file that is written down already stays as it is.</summary>
    internal static Task<int> WriteDownAsync(
        ProteoDbContext context, Guid tenantId, Guid fileId, DateTimeOffset now, DateTimeOffset dueAt,
        CancellationToken cancellationToken) => context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO org.file_deletions (tenant_id, file_id, due_at, attempts, created_at)
            VALUES ({tenantId}, {fileId}, {dueAt}, 0, {now}) ON CONFLICT DO NOTHING
            """,
            cancellationToken);

    /// <summary>Returns nothing for a key that was not made by <see cref="FileService"/>. Such an object is left alone.</summary>
    private static (Guid TenantId, Guid FileId)? ReadKey(string key)
    {
        var parts = key.Split('/');
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out var tenantId))
        {
            return null;
        }

        var name = parts[1].EndsWith(FileService.ThumbnailEnding, StringComparison.Ordinal)
            ? parts[1][..^FileService.ThumbnailEnding.Length]
            : parts[1];
        return Guid.TryParseExact(name, "D", out var fileId) ? (tenantId, fileId) : null;
    }

    private Task<int> WriteDownAsync(Guid tenantId, List<Guid> fileIds, CancellationToken cancellationToken) =>
        InTenantAsync(tenantId, async (services, token) =>
        {
            var context = services.GetRequiredService<ProteoDbContext>();
            if (!await context.Tenants.AnyAsync(row => row.Id == tenantId, token))
            {
                LogUnknownTenant(logger, tenantId);
                return 0;
            }

            var kept = await context.Files.Where(row => fileIds.Contains(row.Id)).Select(row => row.Id).ToListAsync(token);
            var now = clock.GetUtcNow();
            var count = 0;
            foreach (var id in fileIds.Except(kept))
            {
                count += await WriteDownAsync(context, tenantId, id, now, now + LeftoverGrace, token);
            }

            return count;
        }, cancellationToken);

    private async Task<List<DueFile>> FindAsync(
        Func<ProteoDbContext, IQueryable<DueFile>> choose, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await choose(scope.ServiceProvider.GetRequiredService<ProteoDbContext>()).IgnoreQueryFilters()
            .Take(BatchSize).ToListAsync(cancellationToken);
    }

    /// <summary>The record and the note about its content change in one transaction.</summary>
    private Task<bool> EndQuarantineAsync(DueFile file, CancellationToken cancellationToken) =>
        InTenantAsync(file.TenantId, async (services, token) =>
        {
            var context = services.GetRequiredService<ProteoDbContext>();
            var now = clock.GetUtcNow();
            var due = context.Files.Where(
                row => row.Id == file.Id && row.ScanState == FileScanState.Refused && row.ActionDueAt <= now);

            // Only drafts can name a refused file, and they are told that it is gone. A version never has one.
            await context.ProcedureFiles.Where(row => row.FileId == file.Id && due.Any()).ExecuteDeleteAsync(token);

            // The piece of evidence stays and says that it has no file any more.
            await context.InspectionEvidence.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(piece => piece.FileId, (Guid?)null), token);
            await context.Qualifications.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(proof => proof.FileId, (Guid?)null), token);
            await context.FieldProofs.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(proof => proof.FileId, (Guid?)null), token);

            await context.WorkPermits.Where(row => row.ApprovalFileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(permit => permit.ApprovalFileId, (Guid?)null), token);
            await context.WorkPermits.Where(row => row.HandBackFileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(permit => permit.HandBackFileId, (Guid?)null), token);

            // The version of the certificate stays too, and can get another file.
            await context.CertificateVersions.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(version => version.FileId, (Guid?)null), token);

            // The paper of the vendor and its dates stay. What a vendor added or was shown loses only the link.
            await context.VendorDocuments.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(paper => paper.FileId, (Guid?)null), token);
            await context.VendorFiles.Where(row => row.FileId == file.Id && due.Any()).ExecuteDeleteAsync(token);
            // The incident goes on saying that somebody added a file.
            await context.SecurityIncidentFiles.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(evidence => evidence.FileId, (Guid?)null), token);

            // The document stays with its dates, and can get another scan.
            await context.EnvironmentDocuments.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(document => document.FileId, (Guid?)null), token);

            // The manual and its dates stay too, and it can get another PDF.
            await context.Manuals.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(manual => manual.FileId, (Guid?)null), token);

            // The words of the recording stay, and the person goes on with them.
            await context.Transcripts.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(words => words.FileId, (Guid?)null), token);
            await context.Suggestions.Where(row => row.FileId == file.Id && due.Any())
                .ExecuteUpdateAsync(row => row.SetProperty(suggestion => suggestion.FileId, (Guid?)null), token);
            if (await due.ExecuteDeleteAsync(token) == 0)
            {
                return false;
            }

            await WriteDownAsync(context, file.TenantId, file.Id, now, now, token);
            services.GetRequiredService<EventRecorder>().Audit(
                "file.quarantine_ended", FileScanSweep.Subject, file.Id, actorUserId: null);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);

    private async Task<bool> DeleteAsync(DueFile file, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var isTaken = await InTenantAsync(file.TenantId, async (services, token) =>
        {
            var context = services.GetRequiredService<ProteoDbContext>();
            var rows = context.FileDeletions.Where(row => row.FileId == file.Id && row.Attempts == file.Attempts);

            // The database may have been restored since. A file that is in use keeps its content.
            if (await context.Files.AnyAsync(row => row.Id == file.Id, token))
            {
                await rows.ExecuteDeleteAsync(token);
                LogStillUsed(logger, file.Id);
                return false;
            }

            var next = now + Retry.GetPause(file.Attempts + 1, FirstPause, LongestPause);
            return await rows.Where(row => row.DueAt <= now).ExecuteUpdateAsync(
                row => row.SetProperty(item => item.Attempts, file.Attempts + 1).SetProperty(item => item.DueAt, next),
                token) == 1;
        }, cancellationToken);
        if (!isTaken)
        {
            return false;
        }

        await storage.DeleteAsync(FileService.KeyOf(file.TenantId, file.Id), cancellationToken);
        await storage.DeleteAsync(FileService.ThumbnailKeyOf(file.TenantId, file.Id), cancellationToken);
        return await InTenantAsync(file.TenantId, async (services, token) =>
            await services.GetRequiredService<ProteoDbContext>().FileDeletions
                .Where(row => row.FileId == file.Id).ExecuteDeleteAsync(token) == 1, cancellationToken);
    }

    private async Task<T> InTenantAsync<T>(
        Guid tenantId, Func<IServiceProvider, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(tenantId, null), token => work(scope.ServiceProvider, token), cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "The content of file {Id} could not be deleted at attempt {Attempt}: {Reason}")]
    private static partial void LogPostponed(ILogger logger, Guid id, int attempt, string reason);

    [LoggerMessage(LogLevel.Warning, "File {Id} was written down for deletion but is in use. Its content stays.")]
    private static partial void LogStillUsed(ILogger logger, Guid id);

    [LoggerMessage(LogLevel.Warning, "The object store holds files of an unknown organization {TenantId}. They stay.")]
    private static partial void LogUnknownTenant(ILogger logger, Guid tenantId);

    [LoggerMessage(LogLevel.Warning, "{Count} files in the object store have no record. They are deleted after a week.")]
    private static partial void LogLeftovers(ILogger logger, int count);

    private sealed record DueFile(Guid TenantId, Guid Id, int Attempts);
}
