using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Identity.Invitations;

/// <param name="Code">The secret from the link.</param>
/// <param name="DisplayName">The name of a person without an account.</param>
/// <param name="Password">The password of a person without an account. An existing account keeps its own.</param>
public sealed record InvitationAnswer(string Code, string? DisplayName, string? Password);

/// <param name="OrganizationId">The organization that the person belongs to now.</param>
/// <param name="SessionKey">The key of the first session of a new account. Null for a person who is signed in.</param>
public sealed record AcceptedInvitation(Guid OrganizationId, string? SessionKey);

/// <summary>Turns an invitation into a membership. Every unusable code gets the same answer.</summary>
public sealed class InvitationAcceptance(
    ProteoDbContext context, ITenantSession session, NewAccounts accounts, SessionService sessions,
    EventRecorder events, TimeProvider clock)
{
    private const string SignInRequired = "invitation.sign_in_required";

    public async Task<AcceptedInvitation> AcceptAsync(
        InvitationAnswer answer, ActiveSession? active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var hash = LinkCode.Hash(answer.Code ?? string.Empty);
        var found = await FindAsync(hash, cancellationToken);
        if (active is null && found.HasAccount)
        {
            throw new RejectedException(RejectionKind.Conflict, SignInRequired);
        }

        active?.RequireVouchedFor(found.TenantId);
        var userId = active?.UserId ?? Guid.CreateVersion7();
        return await session.ExecuteAsync(new TenantScope(found.TenantId, userId), async token =>
        {
            await context.LockTenantAsync(found.TenantId, token);
            var invitation = await context.Invitations.SingleOrDefaultAsync(row => row.Id == found.Id, token);
            if (invitation is null || !IsOpen(invitation, hash))
            {
                throw Invalid();
            }

            if (active is null)
            {
                await accounts.CreateAsync(
                    userId, invitation.Email!, answer.DisplayName, answer.Password, SignInRequired);
            }
            else
            {
                await RequireSamePersonAsync(userId, invitation, token);
            }

            await JoinAsync(invitation, userId, token);
            var key = active is null
                ? await sessions.StartAsync(found.TenantId, userId, providerId: null, token)
                : null;
            await context.SaveForOpenAccountAsync("version.conflict", token);
            return new AcceptedInvitation(found.TenantId, key);
        }, cancellationToken);
    }

    /// <summary>Accepts for a person whose confirmed address is known, inside the transaction of the caller.</summary>
    internal async Task AcceptOwnAsync(
        Guid tenantId, Guid invitationId, Guid userId, CancellationToken cancellationToken)
    {
        await context.LockTenantAsync(tenantId, cancellationToken);
        var invitation = await context.Invitations.SingleOrDefaultAsync(row => row.Id == invitationId, cancellationToken);
        if (invitation is null || !IsOpen(invitation))
        {
            throw Invalid();
        }

        await RequireSamePersonAsync(userId, invitation, cancellationToken);
        await JoinAsync(invitation, userId, cancellationToken);
        await context.SaveForOpenAccountAsync("version.conflict", cancellationToken);
    }

    internal static RejectedException Invalid() => new(RejectionKind.Invalid, "invitation.invalid");

    private Task<FoundInvitation> FindAsync(byte[] hash, CancellationToken cancellationToken) =>
        session.LookUpAsync(LookupKey.InvitationCodeHash(hash), async token =>
        {
            var now = clock.GetUtcNow();
            return await context.Invitations.IgnoreQueryFilters()
                .Where(row => row.CodeHash == hash && row.Status == InvitationStatus.Pending && row.ExpiresAt > now)
                .Select(row => new FoundInvitation(
                    row.TenantId, row.Id,
                    context.Users.Any(user => user.NormalizedUserName == row.NormalizedEmail)))
                .SingleOrDefaultAsync(token) ?? throw Invalid();
        }, cancellationToken);

    private bool IsOpen(Invitation invitation) =>
        invitation.Status == InvitationStatus.Pending && invitation.ExpiresAt > clock.GetUtcNow();

    private bool IsOpen(Invitation invitation, byte[] hash) =>
        IsOpen(invitation) && invitation.CodeHash is { } stored && stored.AsSpan().SequenceEqual(hash);

    /// <summary>A federated account has no user name here, so an equal address never joins two people.</summary>
    private async Task RequireSamePersonAsync(
        Guid userId, Invitation invitation, CancellationToken cancellationToken)
    {
        if (!await context.Users.AnyAsync(
            row => row.Id == userId && row.NormalizedUserName == invitation.NormalizedEmail, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.other_account");
        }

        if (await context.Memberships.AnyAsync(row => row.UserId == userId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "invitation.already_member");
        }
    }

    private async Task JoinAsync(Invitation invitation, Guid userId, CancellationToken cancellationToken)
    {
        var grants = await context.ReadGrantsOfAsync(invitation.Id, cancellationToken);
        var vendorAccess = await FindVendorAccessAsync(invitation, cancellationToken);
        if (!await MayStillInviteAsync(invitation, grants, cancellationToken)
            || !await context.HaveActiveFacilitiesAsync(grants, cancellationToken))
        {
            throw Invalid();
        }

        var now = clock.GetUtcNow();
        var member = new Membership
        {
            Id = Guid.CreateVersion7(),
            TenantId = invitation.TenantId,
            UserId = userId,
            CreatedAt = now,
            VendorId = invitation.VendorId,
        };
        context.Add(member);
        vendorAccess?.MembershipId = member.Id;
        context.AddRange(grants.Select(grant => new RoleAssignment
        {
            Id = Guid.CreateVersion7(),
            TenantId = invitation.TenantId,
            MembershipId = member.Id,
            FacilityId = grant.FacilityId,
            Role = grant.Role,
            CreatedAt = now,
        }));
        invitation.Status = InvitationStatus.Accepted;
        invitation.CodeHash = null;
        invitation.PhoneCodeHash = null;
        invitation.Version++;
        events.Audit("invitation.accepted", "invitation", invitation.Id, userId, new { MemberId = member.Id });
    }

    private async Task<bool> MayStillInviteAsync(
        Invitation invitation, List<Grant> grants, CancellationToken cancellationToken)
    {
        var inviterId = await context.Memberships.Where(row => row.Id == invitation.InvitedByMembershipId)
            .Select(row => row.UserId).SingleAsync(cancellationToken);
        var rights = await context.ReadGrantsAsync(inviterId, cancellationToken);
        if (invitation.VendorId is { } vendorId)
        {
            return AccessRules.ScopeOf(rights, Permission.ManageVendors) is { } managed
                && await context.ManagesVendorAsync(managed, vendorId, cancellationToken);
        }

        return AccessRules.ScopeOf(rights, Permission.AssignRoles) is { } scope
            && grants.All(grant => scope.Covers(grant) && AccessRules.Holds(rights, grant));
    }

    /// <summary>What a person of a vendor may work on. It can end before somebody accepts.</summary>
    private async Task<VendorAccess?> FindVendorAccessAsync(Invitation invitation, CancellationToken cancellationToken)
    {
        if (invitation.VendorId is not { } vendorId)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        return await context.VendorAccesses.SingleOrDefaultAsync(
            row => row.InvitationId == invitation.Id && row.EndedAt == null && row.ValidUntil > now
                && context.Vendors.Any(vendor => vendor.Id == vendorId && vendor.IsActive), cancellationToken)
            ?? throw Invalid();
    }

    private sealed record FoundInvitation(Guid TenantId, Guid Id, bool HasAccount);
}
