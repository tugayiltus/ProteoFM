using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace ProteoFM.Modules.Importing;

/// <summary>Limits how many files one account sends. Every instance counts for itself.</summary>
public sealed class ImportFileLimit(IOptions<ImportOptions> options) : IDisposable
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly PartitionedRateLimiter<Guid> limiter = PartitionedRateLimiter.Create<Guid, Guid>(
        userId => RateLimitPartition.GetFixedWindowLimiter(
            userId,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = options.Value.FilesPerMinute, Window = Window }));

    public bool TryEnter(Guid userId)
    {
        using var lease = limiter.AttemptAcquire(userId);
        return lease.IsAcquired;
    }

    public void Dispose() => limiter.Dispose();
}
