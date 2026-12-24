using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Federation;

public sealed record LinkRequestView(
    Guid Id, Guid ProviderId, string ProviderName, string SubjectId, string? Email, string? DisplayName,
    DateTimeOffset ExpiresAt);

public sealed record LinkedIdentity(Guid Id, Guid ProviderId, string ProviderName, DateTimeOffset CreatedAt);

public sealed record MemberIdentity(
    Guid Id, Guid UserId, string DisplayName, string? Email, string SubjectId, DateTimeOffset CreatedAt);

/// <summary>Decides which member an external identity belongs to. A link never changes anybody's roles.</summary>
public sealed class IdentityLinks(
    ProteoDbContext context, ITenantSession session, OrganizationAccess access, UserManager<User> users,
    EventRecorder events, TimeProvider clock)
{
    /// <summary>An administrator decided for a member, so the member hears about it by mail.</summary>
    public const string ApprovedEvent = "identity.link_approved";

    public Task<IReadOnlyList<LinkedIdentity>> ListOwnAsync(
        ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync<IReadOnlyList<LinkedIdentity>>(
            new TenantScope(active.TenantId, active.UserId),
            async token => await context.ExternalIdentities.Where(row => row.UserId == active.UserId)
                .Join(context.AuthProviders, row => row.ProviderId, row => row.Id, (identity, provider) =>
                    new LinkedIdentity(identity.Id, provider.Id, provider.Name, identity.CreatedAt))
                .ToListAsync(token),
            cancellationToken);
    }

    public Task UnlinkOwnAsync(ActiveSession active, Guid identityId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync(
            new TenantScope(active.TenantId, active.UserId),
            token => UnlinkAsync(
                context.ExternalIdentities.Where(row => row.Id == identityId && row.UserId == active.UserId),
                active.UserId, token),
            cancellationToken);
    }

    public Task<IReadOnlyList<MemberIdentity>> ListAsync(
        ActiveSession active, Guid providerId, CancellationToken cancellationToken) =>
        access.ExecuteAsync<IReadOnlyList<MemberIdentity>>(
            active, Permission.ManageOrgSettings,
            async token => await context.ExternalIdentities.Where(row => row.ProviderId == providerId)
                .Join(context.MemberProfiles, row => row.UserId, row => row.UserId, (identity, member) =>
                    new MemberIdentity(
                        identity.Id, member.UserId, member.DisplayName, member.Email, identity.SubjectId,
                        identity.CreatedAt))
                .ToListAsync(token),
            cancellationToken);

    public Task RemoveAsync(
        ActiveSession active, Guid providerId, Guid identityId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(
            active, Permission.ManageOrgSettings,
            token => UnlinkAsync(
                context.ExternalIdentities.Where(row => row.Id == identityId && row.ProviderId == providerId),
                active.UserId, token),
            cancellationToken);
    }

    public Task<IReadOnlyList<LinkRequestView>> ListRequestsAsync(
        ActiveSession active, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return access.ExecuteAsync<IReadOnlyList<LinkRequestView>>(
            active, Permission.ManageOrgSettings,
            async token => await context.IdentityLinkRequests.Where(row => row.ExpiresAt > now)
                .OrderBy(row => row.CreatedAt)
                .Join(context.AuthProviders, row => row.ProviderId, row => row.Id, (request, provider) =>
                    new LinkRequestView(
                        request.Id, provider.Id, provider.Name, request.SubjectId, request.Email,
                        request.DisplayName, request.ExpiresAt))
                .ToListAsync(token),
            cancellationToken);
    }

    /// <summary>Links the identity of a request to the active member with this address.</summary>
    public Task ApproveAsync(
        ActiveSession active, Guid requestId, string memberEmail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var name = users.NormalizeName(memberEmail);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            var request = await TakeAsync(requestId, token);
            var userId = await context.MemberProfiles
                .Where(row => row.NormalizedUserName == name
                    && context.Memberships.Any(member => member.UserId == row.UserId && member.IsActive))
                .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.Invalid, "member.not_found");
            var linked = new ExternalIdentity
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                UserId = userId,
                ProviderId = request.ProviderId,
                AuthorityKey = request.AuthorityKey,
                SubjectId = request.SubjectId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(linked);
            events.Audit(
                ApprovedEvent, "user", userId, active.UserId,
                new { request.ProviderId, identityId = linked.Id });
            events.Publish(ApprovedEvent, $"{linked.Id}", new AccountEvent(userId));
            await context.SaveOrRejectAsync(FederatedSignIn.LinkedElsewhere, token);
            return true;
        }, cancellationToken);
    }

    public Task RejectAsync(ActiveSession active, Guid requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            var request = await TakeAsync(requestId, token);
            events.Audit("identity.link_rejected", "auth_provider", request.ProviderId, active.UserId);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    /// <summary>Removes the request. Two administrators cannot decide about it at the same time.</summary>
    private async Task<IdentityLinkRequest> TakeAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var request = await context.IdentityLinkRequests.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == requestId && row.ExpiresAt > now, cancellationToken)
            ?? throw NotFound();
        return await context.IdentityLinkRequests.Where(row => row.Id == requestId)
            .ExecuteDeleteAsync(cancellationToken) == 1 ? request : throw NotFound();
    }

    private async Task<bool> UnlinkAsync(
        IQueryable<ExternalIdentity> found, Guid actorUserId, CancellationToken cancellationToken)
    {
        var identity = await found.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw NotFound();
        if (await found.ExecuteDeleteAsync(cancellationToken) == 0)
        {
            throw NotFound();
        }

        // The identity goes first: a parallel sign-in has either stored its session by now, or it finds no
        // identity. Another provider entry can have taken over the issuer, so the session's entry proves nothing.
        await context.Sessions.Where(row => row.UserId == identity.UserId && row.ProviderId != null)
            .ExecuteDeleteAsync(cancellationToken);
        events.Audit(
            "identity.unlinked", "user", identity.UserId, actorUserId,
            new { identity.ProviderId, identityId = identity.Id });
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }
}
