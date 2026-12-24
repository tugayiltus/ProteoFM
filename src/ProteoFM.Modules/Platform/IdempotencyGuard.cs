using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Platform;

/// <summary>Names one intended write. The hash tells a repeat from a different request with the same key.</summary>
public sealed record WriteKey(string Operation, string Key, byte[] RequestHash);

/// <summary>Lets a write that carries a key happen once.</summary>
public sealed class IdempotencyGuard(ProteoDbContext context, TenantContext tenant, TimeProvider clock)
{
    private const string LockWait = "2s";

    /// <summary>Waits for a parallel request with the same key and refuses a repeat. Null means no key was sent.</summary>
    public async Task EnterAsync(WriteKey? key, CancellationToken cancellationToken)
    {
        if (key is null)
        {
            return;
        }

        var (tenantId, userId) = GetOwner();
        var name = $"{tenantId}:{userId}:{key.Operation}:{key.Key}";
        try
        {
            await context.Database.ExecuteSqlAsync(
                $"SELECT set_config('lock_timeout', {LockWait}, true)", cancellationToken);
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))", cancellationToken);
            await context.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', '0', true)", cancellationToken);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            throw new RejectedException(RejectionKind.Conflict, "idempotency.in_progress");
        }

        var earlier = await context.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(
            row => row.UserId == userId && row.Operation == key.Operation && row.Key == key.Key, cancellationToken);
        if (earlier is null)
        {
            return;
        }

        throw earlier.RequestHash.AsSpan().SequenceEqual(key.RequestHash)
            ? new RejectedException(RejectionKind.Conflict, "idempotency.replayed") { Location = earlier.Location }
            : new RejectedException(RejectionKind.Mismatch, "idempotency.mismatch");
    }

    /// <summary>Remembers the key in the transaction of the write. A write that fails leaves the key unused.</summary>
    public void Complete(WriteKey? key, string location)
    {
        if (key is null)
        {
            return;
        }

        var (tenantId, userId) = GetOwner();
        context.Add(new IdempotencyRecord
        {
            TenantId = tenantId,
            UserId = userId,
            Operation = key.Operation,
            Key = key.Key,
            RequestHash = key.RequestHash,
            Location = location,
            CreatedAt = clock.GetUtcNow(),
        });
    }

    private (Guid TenantId, Guid UserId) GetOwner() => tenant.Current is { UserId: { } userId } scope
        ? (scope.TenantId, userId)
        : throw new InvalidOperationException("Idempotent writes need a tenant session with a person.");
}
