using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <param name="Language">The language of the person for this one request.</param>
/// <param name="VendorId">The vendor of a person from outside, who reaches only the vendor portal.</param>
public sealed record ActiveSession(
    Guid Id, Guid TenantId, Guid UserId, Guid? ProviderId, DateTimeOffset ExpiresAt, string Language,
    Guid? VendorId = null)
{
    /// <summary>The language that is open in the app, or that of the session when the call names none.</summary>
    internal string LanguageFor(string? open) =>
        open is null ? Language
        : Languages.IsSupported(open) ? open
        : throw FieldChecks.NotSupported("language");

    /// <summary>One organization's identity provider does not vouch for a person in another organization.</summary>
    internal void RequireVouchedFor(Guid tenantId)
    {
        if (ProviderId is not null && tenantId != TenantId)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.reauthentication_required");
        }
    }
}

public enum SwitchOutcome
{
    Switched,
    NotAMember,
    ReauthenticationRequired,
    SessionEnded,
}

/// <summary>Starts, checks and ends server-side sessions.</summary>
public sealed class SessionService(
    ProteoDbContext context, ITenantSession session, EventRecorder events, IOptions<SessionOptions> limits, TimeProvider clock)
{
    private const int KeySize = 32;

    // Saving every request would turn each read into a write.
    private static readonly TimeSpan ActivityPrecision = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Adds a session inside the running tenant session of the person and returns the key for the cookie. It takes the
    /// place of the short time to open an organization, which ends here.
    /// </summary>
    /// <param name="tenantId">The organization of the session.</param>
    /// <param name="userId">The signed-in person.</param>
    /// <param name="providerId">The identity provider, or null for a local password.</param>
    /// <param name="expiresAt">The end of an earlier sign-in that this session continues, or an earlier limit.</param>
    /// <param name="upstreamSessionId">The name of the session at the identity provider.</param>
    /// <param name="authenticatedAt">When the provider asked the person to prove who they are, if it is known.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    public async Task<string> StartAsync(
        Guid tenantId, Guid userId, Guid? providerId, CancellationToken cancellationToken,
        DateTimeOffset? expiresAt = null, string? upstreamSessionId = null,
        DateTimeOffset? authenticatedAt = null)
    {
        await EndOnboardingAsync(userId, cancellationToken);
        var key = RandomNumberGenerator.GetBytes(KeySize);
        var now = clock.GetUtcNow();
        var started = new UserSession
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            ProviderId = providerId,
            UpstreamSessionId = upstreamSessionId,
            KeyHash = SHA256.HashData(key),
            AuthenticatedAt = authenticatedAt,
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = expiresAt ?? now + limits.Value.Absolute,
        };
        context.Add(started);
        events.Audit("session.started", "session", started.Id, userId);
        return Convert.ToHexString(key);
    }

    /// <summary>Finds the session of a cookie while it is valid and its person is still an active member.</summary>
    /// <param name="key">The key in the cookie.</param>
    /// <param name="browserLanguage">The language of the browser, for a person who has not chosen one.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public async Task<ActiveSession?> FindAsync(
        string key, string? browserLanguage, CancellationToken cancellationToken)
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
        if (stored is null || now >= stored.ExpiresAt || now >= stored.LastSeenAt + limits.Value.Idle)
        {
            return null;
        }

        return await session.ExecuteAsync(new TenantScope(stored.TenantId, stored.UserId), async token =>
        {
            var member = await context.Memberships.Where(row => row.UserId == stored.UserId && row.IsActive)
                .Select(row => new
                {
                    row.VendorId,
                    Saved = context.Users.Where(user => user.Id == row.UserId).Select(user => user.Locale).Single(),
                    Organization = context.Tenants.Where(tenant => tenant.Id == row.TenantId)
                        .Select(tenant => tenant.DefaultLocale).Single(),
                }).SingleOrDefaultAsync(token);
            if (member is null)
            {
                return null;
            }

            if (now - stored.LastSeenAt >= ActivityPrecision)
            {
                await context.Sessions.Where(row => row.Id == stored.Id)
                    .ExecuteUpdateAsync(row => row.SetProperty(item => item.LastSeenAt, now), token);
            }

            return new ActiveSession(
                stored.Id, stored.TenantId, stored.UserId, stored.ProviderId, stored.ExpiresAt,
                Languages.Choose(member.Saved, browserLanguage, member.Organization), member.VendorId);
        }, cancellationToken);
    }

    /// <returns>Whether this call ended the session. Only one of several parallel calls does.</returns>
    public Task<bool> EndAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync(
            new TenantScope(active.TenantId, active.UserId), async token =>
            {
                await EndOnboardingAsync(active.UserId, token);
                return await DeleteAsync(active, token);
            }, cancellationToken);
    }

    /// <summary>
    /// Ends the sessions of a person in every organization, inside the running tenant session, and the short time to
    /// open an organization with them.
    /// </summary>
    /// <returns>The number of ended sessions.</returns>
    public async Task<int> EndAllOfAsync(Guid userId, Guid? exceptSessionId, CancellationToken cancellationToken)
    {
        await EndOnboardingAsync(userId, cancellationToken);
        return await context.Sessions.IgnoreQueryFilters()
            .Where(row => row.UserId == userId && row.Id != exceptSessionId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Exchanges a local session for one in another organization of the same person.</summary>
    public async Task<(SwitchOutcome Outcome, string? Key)> SwitchAsync(
        ActiveSession active, Guid organizationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);

        // One organization's identity provider does not vouch for a person in another organization. This comes
        // first, so that such a session learns nothing about other memberships.
        if (active.ProviderId is not null)
        {
            return (SwitchOutcome.ReauthenticationRequired, null);
        }

        var target = new TenantScope(organizationId, active.UserId);
        if (!await session.ExecuteAsync(
            target,
            token => context.Memberships.AnyAsync(row => row.UserId == active.UserId && row.IsActive, token),
            cancellationToken))
        {
            return (SwitchOutcome.NotAMember, null);
        }

        return await session.ExecuteAsync<(SwitchOutcome, string?)>(
            new TenantScope(active.TenantId, active.UserId), async token =>
            {
                // Account changes lock the account before they end its sessions. Without the same lock,
                // the new session could start unseen and outlive the change.
                await context.LockUserAsync(active.UserId, token);

                // A session that was revoked or exchanged meanwhile must not start another one.
                if (!await DeleteAsync(active, token))
                {
                    return (SwitchOutcome.SessionEnded, null);
                }

                await session.MoveToAsync(organizationId, token);
                var key = await StartAsync(organizationId, active.UserId, null, token, active.ExpiresAt);
                await context.SaveChangesAsync(token);
                return (SwitchOutcome.Switched, key);
            }, cancellationToken);
    }

    private Task<int> EndOnboardingAsync(Guid userId, CancellationToken cancellationToken) =>
        context.OnboardingSessions.Where(row => row.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    private async Task<bool> DeleteAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        if (await context.Sessions.Where(row => row.Id == active.Id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return false;
        }

        events.Audit("session.ended", "session", active.Id, active.UserId);
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }
}
