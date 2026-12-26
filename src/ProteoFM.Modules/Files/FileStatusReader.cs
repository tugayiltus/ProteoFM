using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Files;

/// <param name="Waiting">Files that nobody can open yet.</param>
/// <param name="Failed">Files among them that a scan could not check.</param>
/// <param name="Refused">Files in quarantine.</param>
/// <param name="Deletions">Files whose content still has to leave the object store.</param>
/// <param name="OldestAge">The time since the oldest waiting file was added.</param>
/// <param name="SignatureAge">The age of what the scanner knows, or null when it does not answer.</param>
/// <param name="IsScannerTrusted">False when the scanner passes samples that it has to stop.</param>
public sealed record FileStatus(
    int Waiting, int Failed, int Refused, int Deletions, TimeSpan OldestAge, TimeSpan? SignatureAge,
    bool IsScannerTrusted);

/// <summary>Counts over all organizations, for the operator.</summary>
public sealed class FileStatusReader(IServiceScopeFactory scopes, IFileScanner scanner, ScannerProof proof, TimeProvider clock)
{
    public async Task<FileStatus> ReadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();

        // The worker sees only files with something to do, so the clean ones do not count.
        var states = await context.Files.IgnoreQueryFilters().Where(row => row.ScanState != FileScanState.Clean)
            .GroupBy(row => row.ScanState)
            .Select(group => new { group.Key, Count = group.Count(), Oldest = group.Min(row => row.CreatedAt) })
            .ToListAsync(cancellationToken);
        var deletions = await context.FileDeletions.IgnoreQueryFilters().CountAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var open = states.Where(row => row.Key != FileScanState.Refused).ToList();
        var (age, isTrusted) = await ReadScannerAsync(now, cancellationToken);
        return new FileStatus(
            open.Sum(row => row.Count), CountOf(FileScanState.Failed), CountOf(FileScanState.Refused), deletions,
            open.Count == 0 ? TimeSpan.Zero : now - open.Min(row => row.Oldest),
            age, isTrusted);

        int CountOf(FileScanState state) => states.SingleOrDefault(row => row.Key == state)?.Count ?? 0;
    }

    private async Task<(TimeSpan? Age, bool IsTrusted)> ReadScannerAsync(
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        TimeSpan? age = null;
        try
        {
            age = now - await scanner.GetSignatureDateAsync(cancellationToken);
            await proof.ProveAsync(cancellationToken);
            return (age, true);
        }
        catch (ScannerUntrustedException)
        {
            return (age, false);
        }
        catch (ScanFailedException)
        {
            // No age is the answer: the monitor reports it as a warning.
            return (null, true);
        }
    }
}
