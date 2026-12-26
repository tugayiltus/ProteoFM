using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.PersonalData;

/// <summary>
/// Two ways out that the person takes alone. Leaving ends the membership in one organization. Closing ends the
/// account and with it every membership. Neither of them deletes data.
/// </summary>
public sealed class AccountExit(
    ProteoDbContext context, ITenantSession session, IdentityProof proof, AccountSecurityService security,
    MembershipEnd end, PersonalDataClearing clearing, SessionService sessions, EventRecorder events,
    PhoneCodes phoneCodes, TimeProvider clock)
{
    private const string LeftAction = "member.left";

    /// <summary>Leaves the organization of the session. A repeat finds nothing left to do.</summary>
    public async Task LeaveAsync(
        ActiveSession active, Credentials? credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        await proof.RequireAsync(active, credentials, cancellationToken);
        await session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            await LeaveCurrentAsync(active.TenantId, active.UserId, token);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Leaves every organization, withdraws every open request to join one, and makes the account unusable, all or
    /// nothing. Name and address stay until the organizations of the person have decided about them.
    /// </summary>
    public async Task CloseAsync(
        ActiveSession active, Credentials? credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var isVouchedByProvider = await ConfirmOwnerAsync(active, credentials, cancellationToken);
        await session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            // The account belongs to the person and not to one organization. An ended membership counts too, because
            // that organization still has to decide about the data.
            if (isVouchedByProvider && await OwnMemberships(active.UserId)
                .AnyAsync(row => row.TenantId != active.TenantId, token))
            {
                throw IdentityProof.ReauthenticationRequired();
            }

            // Always in the same order, so that two of these cannot wait for each other.
            var organizations = await OwnMemberships(active.UserId).Select(row => row.TenantId)
                .Union(OwnJoinRequests(active.UserId).Select(row => row.TenantId))
                .OrderBy(id => id).ToListAsync(token);
            foreach (var organization in organizations)
            {
                await session.MoveToAsync(organization, token);
                await LeaveCurrentAsync(organization, active.UserId, token);
                await WithdrawJoinRequestsAsync(active.UserId, token);
                await context.ExternalIdentities.Where(row => row.UserId == active.UserId).ExecuteDeleteAsync(token);
            }

            await session.MoveToAsync(active.TenantId, token);
            await CloseAccountAsync(active.UserId, isVouchedByProvider, token);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// The identity provider of one organization must not end an account that has its own password. Such an account
    /// asks for that password and the second factor in every kind of session.
    /// </summary>
    /// <returns>Whether only the identity provider of the session vouches for the person.</returns>
    private async Task<bool> ConfirmOwnerAsync(
        ActiveSession active, Credentials? credentials, CancellationToken cancellationToken)
    {
        var hasPassword = await session.ExecuteAsync(
            new TenantScope(active.TenantId, active.UserId),
            token => context.Users.AnyAsync(row => row.Id == active.UserId && row.PasswordHash != null, token),
            cancellationToken);
        if (hasPassword)
        {
            await security.VerifyAsync(
                active, credentials ?? new Credentials(string.Empty, null, null), cancellationToken);
            return false;
        }

        await proof.RequireAsync(active, credentials, cancellationToken);
        return active.ProviderId is not null;
    }

    private IQueryable<Membership> OwnMemberships(Guid userId) =>
        context.Memberships.IgnoreQueryFilters().Where(row => row.UserId == userId);

    private IQueryable<JoinRequest> OwnJoinRequests(Guid userId) =>
        context.JoinRequests.IgnoreQueryFilters().Where(row => row.UserId == userId);

    private async Task LeaveCurrentAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        await context.LockTenantAsync(tenantId, cancellationToken);
        var member = await context.Memberships.SingleOrDefaultAsync(row => row.UserId == userId, cancellationToken);
        if (member is { IsActive: true })
        {
            await end.EndAsync(member, LeftAction, userId, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Takes the name, the address and the phone number out of the requests to join the current organization. Where the person never
    /// became a member, nobody would decide about these copies later.
    /// </summary>
    private async Task WithdrawJoinRequestsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var requests = await context.JoinRequests.Where(row => row.UserId == userId).ToListAsync(cancellationToken);
        await phoneCodes.ForgetAsync(userId, [.. requests.Select(row => row.Phone).OfType<string>()], cancellationToken);
        foreach (var request in requests)
        {
            if (request.Status == JoinRequestStatus.Pending)
            {
                request.Status = JoinRequestStatus.Withdrawn;
                events.Audit("join_request.withdrawn", "join_request", request.Id, userId);
            }

            request.Email = PersonalDataClearing.NeutralName(request.Id);
            request.DisplayName = request.Email;
            request.Phone = null;
            request.Version++;
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task CloseAccountAsync(
        Guid userId, bool isVouchedByProvider, CancellationToken cancellationToken)
    {
        var user = await context.LockUserAsync(userId, cancellationToken);
        if (user.ClosedAt is not null)
        {
            return;
        }

        if (isVouchedByProvider && user.PasswordHash is not null)
        {
            throw IdentityProof.ReauthenticationRequired();
        }

        // The account is locked now, and the database lets nobody in after this. What came in before the lock, in an
        // organization that was not visited, needs a new start: organizations are always locked before the account.
        if (await OwnMemberships(userId).AnyAsync(row => row.IsActive, cancellationToken)
            || await OwnJoinRequests(userId).AnyAsync(
                row => row.Status == JoinRequestStatus.Pending, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }

        // Without a user name and a password hash there is nothing left to sign in with.
        user.UserName = null;
        user.NormalizedUserName = null;
        user.PasswordHash = null;
        user.TwoFactorEnabled = false;
        user.SecurityStamp = Guid.NewGuid().ToString();
        user.ClosedAt = clock.GetUtcNow();
        user.Version++;
        await context.Set<IdentityUserToken<Guid>>().Where(row => row.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await sessions.EndAllOfAsync(userId, exceptSessionId: null, cancellationToken);
        events.Audit("account.closed", "user", userId, userId);
        await context.SaveChangesAsync(cancellationToken);
        await clearing.ClearClosedAccountAsync(userId, cancellationToken);
    }
}
