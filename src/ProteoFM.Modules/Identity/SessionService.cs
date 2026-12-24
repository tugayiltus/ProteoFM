using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

public sealed record ActiveSession(Guid Id, Guid TenantId, Guid UserId, Guid? ProviderId);

public enum SwitchOutcome
{
    Switched,
    NotAMember,
    ReauthenticationRequired,
}

/// <summary>Starts, checks and ends server-side sessions.</summary>
public sealed class SessionService(ProteoDbContext context, ITenantSession session, TimeProvider clock)
{
    private const int KeySize = 32;
    private static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromHours(10);
    private static readonly TimeSpan IdleLifetime = TimeSpan.FromHours(8);

    // Saving every request would turn each read into a write.
    private static readonly TimeSpan ActivityPrecision = TimeSpan.FromMinutes(1);

    /// <summary>Adds a session inside the running tenant session and returns the key for the cookie.</summary>
    public string Start(Guid tenantId, Guid userId, Guid? providerId)
    {
        var key = RandomNumberGenerator.GetBytes(KeySize);
        var now = clock.GetUtcNow();
        var started = new UserSession
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            ProviderId = providerId,
            KeyHash = SHA256.HashData(key),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now + AbsoluteLifetime,
        };
        context.Add(started);
        AddAudit(tenantId, userId, "session.started", started.Id);
        return Convert.ToHexString(key);
    }

    /// <summary>Finds the session of a cookie while it is valid and its person is still an active member.</summary>
    public async Task<ActiveSession?> FindAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var bytes = new byte[KeySize];
        if (key.Length != KeySize * 2 || Convert.FromHexString(key, bytes, out _, out _) != System.Buffers.OperationStatus.Done)
        {
            return null;
        }

        var hash = SHA256.HashData(bytes);
        var stored = await session.LookUpAsync(
            LookupKey.SessionKeyHash(hash),
            token => context.Sessions.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(row => row.KeyHash == hash, token),
            cancellationToken);
        var now = clock.GetUtcNow();
        if (stored is null || now >= stored.ExpiresAt || now >= stored.LastSeenAt + IdleLifetime)
        {
            return null;
        }

        return await session.ExecuteAsync(new TenantScope(stored.TenantId, stored.UserId), async token =>
        {
            if (!await context.Memberships.AnyAsync(row => row.UserId == stored.UserId && row.IsActive, token))
            {
                return null;
            }

            if (now - stored.LastSeenAt >= ActivityPrecision)
            {
                await context.Sessions.Where(row => row.Id == stored.Id)
                    .ExecuteUpdateAsync(row => row.SetProperty(item => item.LastSeenAt, now), token);
            }

            return new ActiveSession(stored.Id, stored.TenantId, stored.UserId, stored.ProviderId);
        }, cancellationToken);
    }

    public Task EndAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            if (await context.Sessions.Where(row => row.Id == active.Id).ExecuteDeleteAsync(token) > 0)
            {
                AddAudit(active.TenantId, active.UserId, "session.ended", active.Id);
                await context.SaveChangesAsync(token);
            }

            return true;
        }, cancellationToken);
    }

    /// <summary>Replaces a local session with one in another organization of the same person.</summary>
    public async Task<(SwitchOutcome Outcome, string? Key)> SwitchAsync(
        ActiveSession active, Guid organizationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var result = await session.ExecuteAsync(new TenantScope(organizationId, active.UserId), async token =>
        {
            if (!await context.Memberships.AnyAsync(row => row.UserId == active.UserId && row.IsActive, token))
            {
                return (SwitchOutcome.NotAMember, (string?)null);
            }

            // One organization's identity provider does not vouch for a person in another organization.
            if (active.ProviderId is not null)
            {
                return (SwitchOutcome.ReauthenticationRequired, null);
            }

            var key = Start(organizationId, active.UserId, null);
            await context.SaveChangesAsync(token);
            return (SwitchOutcome.Switched, key);
        }, cancellationToken);
        if (result.Item1 == SwitchOutcome.Switched)
        {
            await EndAsync(active, cancellationToken);
        }

        return result;
    }

    private void AddAudit(Guid tenantId, Guid userId, string action, Guid sessionId) => context.Add(new AuditEvent
    {
        Id = Guid.CreateVersion7(),
        TenantId = tenantId,
        ActorUserId = userId,
        Action = action,
        SubjectType = "session",
        SubjectId = sessionId,
        OccurredAt = clock.GetUtcNow(),
    });
}
