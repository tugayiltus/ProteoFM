using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>An identity that a provider has just proved.</summary>
/// <param name="SubjectId">The provider's stable identifier of the person.</param>
/// <param name="Email">What the provider says. It is shown to administrators and never links an account.</param>
/// <param name="DisplayName">The name at the provider, for administrators.</param>
/// <param name="UpstreamSessionId">The provider's name of its own session.</param>
/// <param name="AuthenticatedAt">When the provider asked the person to prove who they are, if it says so.</param>
public sealed record ProvenIdentity(
    string SubjectId, string? Email, string? DisplayName, string? UpstreamSessionId = null,
    DateTimeOffset? AuthenticatedAt = null)
{
    internal const int MaxIdLength = 500;

    internal bool IsUsable =>
        SubjectId is { Length: > 0 and <= MaxIdLength } && UpstreamSessionId is null or { Length: <= MaxIdLength };
}

/// <summary>Turns a proven identity into a session, or into a request to link it.</summary>
public sealed class FederatedSignIn(
    ProteoDbContext context, ITenantSession session, SessionService sessions, CredentialCheck check,
    EventRecorder events, IOptions<SessionOptions> limits, TimeProvider clock)
{
    public const string Failed = "auth.federation_failed";
    public const string Unavailable = "auth.provider_unavailable";
    public const string NotLinked = "auth.identity_not_linked";
    public const string AccessRevoked = "auth.access_revoked";
    public const string LinkedElsewhere = "auth.identity_linked_elsewhere";
    private static readonly TimeSpan LinkRequestLifetime = TimeSpan.FromHours(24);

    // Every sign-in of an organization would otherwise wait for the same provider row.
    private static readonly TimeSpan SuccessPrecision = TimeSpan.FromMinutes(1);

    /// <param name="secondFactor">Null when the provider is responsible for the second factor itself.</param>
    /// <returns>The key of the new session, or the code of the problem.</returns>
    public async Task<(string? Key, string? Error)> SignInAsync(
        FederatedProvider provider, ProvenIdentity identity, Credentials? secondFactor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(identity);
        if (!identity.IsUsable)
        {
            return (null, Failed);
        }

        // Only a scope with the person in it can lock the account. The transaction below checks the owner again.
        var owner = await session.ExecuteAsync(
            new TenantScope(provider.TenantId, null),
            token => context.ExternalIdentities
                .Where(row => row.AuthorityKey == provider.AuthorityKey && row.SubjectId == identity.SubjectId)
                .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(token),
            cancellationToken);
        var result = await session.ExecuteAsync<(string? Key, string? Error)>(
            new TenantScope(provider.TenantId, owner), async token =>
            {
                if (!await IsCurrentAsync(provider, token))
                {
                    return (null, Failed);
                }

                // The lock makes a parallel unlink wait, so that it finds the session that starts here.
                var userId = await context.ExternalIdentities
                    .FromSql(
                        $"""
                        SELECT * FROM identity.external_identities
                        WHERE tenant_id = {provider.TenantId} AND authority_key = {provider.AuthorityKey}
                            AND subject_id = {identity.SubjectId}
                        FOR SHARE
                        """)
                    .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(token);
                if (userId is null)
                {
                    await RequestLinkAsync(provider, identity, token);
                    return (null, NotLinked);
                }

                if (userId != owner)
                {
                    return (null, Failed);
                }

                if (secondFactor is not null
                    && await CheckSecondFactorAsync(userId.Value, secondFactor, token) is { } problem)
                {
                    return (null, problem);
                }

                if (!await context.Memberships.AnyAsync(row => row.UserId == userId && row.IsActive, token))
                {
                    events.Audit("session.rejected", "user", userId.Value, actorUserId: null);
                    await context.SaveChangesAsync(token);
                    return (null, AccessRevoked);
                }

                var minutes = Math.Min(
                    provider.Settings.SessionMinutes ?? int.MaxValue, limits.Value.AbsoluteMinutes);
                // A directory has checked the password in this very call.
                var now = clock.GetUtcNow();
                var key = await sessions.StartAsync(
                    provider.TenantId, userId.Value, provider.Id, token, now.AddMinutes(minutes), identity.UpstreamSessionId,
                    secondFactor is null ? identity.AuthenticatedAt : now);
                await context.SaveChangesAsync(token);
                return (key, null);
            }, cancellationToken);
        if (result.Key is not null)
        {
            await RecordSuccessAsync(provider, cancellationToken);
        }

        return result;
    }

    /// <returns>The code of the problem, or null.</returns>
    private async Task<string?> CheckSecondFactorAsync(
        Guid userId, Credentials secondFactor, CancellationToken cancellationToken)
    {
        var user = await context.LockUserAsync(userId, cancellationToken);
        var result = await check.CheckSecondFactorAsync(user, secondFactor.Code, secondFactor.RecoveryCode);
        if (result is CredentialResult.Invalid or CredentialResult.MfaInvalid)
        {
            events.Audit("session.rejected", "user", userId, actorUserId: null);
        }

        await context.SaveChangesAsync(cancellationToken);
        return result switch
        {
            CredentialResult.Valid => null,
            CredentialResult.MfaRequired => "auth.mfa_required",
            CredentialResult.MfaInvalid => "auth.mfa_invalid",
            _ => DirectorySignIn.InvalidCredentials,
        };
    }

    /// <summary>Links the identity to the signed-in person, who has just proved the local password as well.</summary>
    /// <returns>The code of the problem, or null.</returns>
    public Task<string?> LinkAsync(
        ActiveSession active, FederatedProvider provider, ProvenIdentity identity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(identity);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            if (provider.TenantId != active.TenantId || !identity.IsUsable || !await IsCurrentAsync(provider, token))
            {
                return Failed;
            }

            var owner = await context.ExternalIdentities
                .Where(row => row.AuthorityKey == provider.AuthorityKey && row.SubjectId == identity.SubjectId)
                .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(token);
            if (owner is not null)
            {
                return owner == active.UserId ? null : LinkedElsewhere;
            }

            var linked = new ExternalIdentity
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                UserId = active.UserId,
                ProviderId = provider.Id,
                AuthorityKey = provider.AuthorityKey,
                SubjectId = identity.SubjectId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(linked);
            events.Audit(
                "identity.linked", "user", active.UserId, active.UserId,
                new { providerId = provider.Id, identityId = linked.Id });
            await context.IdentityLinkRequests
                .Where(row => row.AuthorityKey == provider.AuthorityKey && row.SubjectId == identity.SubjectId)
                .ExecuteDeleteAsync(token);
            await context.SaveOrRejectAsync(LinkedElsewhere, token);
            return (string?)null;
        }, cancellationToken);
    }

    /// <summary>
    /// Records that the provider has just asked the person of this session again. Only the same person at the same
    /// provider counts, and only the time that the provider itself names.
    /// </summary>
    /// <returns>The code of the problem, or null.</returns>
    public Task<string?> ConfirmAsync(
        ActiveSession active, FederatedProvider provider, ProvenIdentity identity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(identity);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            if (provider.TenantId != active.TenantId || provider.Id != active.ProviderId || !identity.IsUsable
                || !await IsCurrentAsync(provider, token)
                || !await context.ExternalIdentities.AnyAsync(
                    row => row.AuthorityKey == provider.AuthorityKey && row.SubjectId == identity.SubjectId
                        && row.UserId == active.UserId,
                    token))
            {
                return Failed;
            }

            if (!IdentityProof.IsRecent(identity.AuthenticatedAt, clock.GetUtcNow()))
            {
                return IdentityProof.ReauthenticationCode;
            }

            var updated = await context.Sessions.Where(row => row.Id == active.Id).ExecuteUpdateAsync(
                row => row.SetProperty(item => item.AuthenticatedAt, identity.AuthenticatedAt), token);
            if (updated == 0)
            {
                return Failed;
            }

            events.Audit("session.reauthenticated", "session", active.Id, active.UserId);
            await context.SaveChangesAsync(token);
            return (string?)null;
        }, cancellationToken);
    }

    /// <summary>Ends sessions because the provider says that its own session is over.</summary>
    /// <param name="provider">The provider that sent the message.</param>
    /// <param name="subjectId">The person, if the provider names one.</param>
    /// <param name="upstreamSessionId">The provider's session, if it names one.</param>
    /// <param name="startedBefore">Later sessions belong to a new sign-in and stay.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public Task EndSessionsAsync(
        FederatedProvider provider, string? subjectId, string? upstreamSessionId, DateTimeOffset startedBefore,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return session.ExecuteAsync(new TenantScope(provider.TenantId, null), async token =>
        {
            // Without a session name in the message, it ends every session of the person at this provider.
            var ended = await context.Sessions
                .Where(row => row.ProviderId == provider.Id && row.CreatedAt < startedBefore
                    && ((upstreamSessionId != null && row.UpstreamSessionId == upstreamSessionId)
                        || ((upstreamSessionId == null || row.UpstreamSessionId == null)
                            && context.ExternalIdentities.Any(item => item.UserId == row.UserId
                                && item.AuthorityKey == provider.AuthorityKey && item.SubjectId == subjectId))))
                .ExecuteDeleteAsync(token);
            if (ended > 0)
            {
                events.Audit(
                    "provider.sessions_ended_upstream", "auth_provider", provider.Id, actorUserId: null, new { ended });
                await context.SaveChangesAsync(token);
            }

            return ended;
        }, cancellationToken);
    }

    // The lock makes a parallel edit or disable wait. A sign-in never finishes with an outdated configuration.
    private Task<bool> IsCurrentAsync(FederatedProvider provider, CancellationToken cancellationToken) =>
        context.AuthProviders
            .FromSql($"SELECT * FROM identity.auth_providers WHERE id = {provider.Id} FOR SHARE")
            .AnyAsync(row => row.IsEnabled && row.Revision == provider.Revision
                && row.AuthorityKey == provider.AuthorityKey, cancellationToken);

    private async Task RequestLinkAsync(
        FederatedProvider provider, ProvenIdentity identity, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await context.IdentityLinkRequests.Where(row => row.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        // Two attempts of the same person can arrive together. The later one renews the request.
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity.identity_link_requests
                (id, tenant_id, provider_id, authority_key, subject_id, email, display_name, created_at, expires_at)
            VALUES ({Guid.CreateVersion7()}, {provider.TenantId}, {provider.Id}, {provider.AuthorityKey},
                {identity.SubjectId}, {Shorten(identity.Email)}, {Shorten(identity.DisplayName)}, {now},
                {now + LinkRequestLifetime})
            ON CONFLICT (tenant_id, authority_key, subject_id) DO UPDATE SET provider_id = excluded.provider_id,
                email = excluded.email, display_name = excluded.display_name, expires_at = excluded.expires_at
            """,
            cancellationToken);
    }

    private static string? Shorten(string? text) =>
        text?.Length > IdentityLinkRequest.MaxTextLength ? text[..IdentityLinkRequest.MaxTextLength] : text;

    private Task<int> RecordSuccessAsync(FederatedProvider provider, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var outdated = now - SuccessPrecision;
        return session.ExecuteAsync(
            new TenantScope(provider.TenantId, null),
            token => context.AuthProviders
                .Where(row => row.Id == provider.Id && (row.LastSuccessAt == null || row.LastSuccessAt < outdated))
                .ExecuteUpdateAsync(row => row.SetProperty(item => item.LastSuccessAt, now), token),
            cancellationToken);
    }
}
