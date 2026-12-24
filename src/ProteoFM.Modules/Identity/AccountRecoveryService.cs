using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Resets passwords and confirms addresses with links that the worker sends by mail.</summary>
public sealed class AccountRecoveryService(
    ProteoDbContext context, ITenantSession session, MemberLookup members, UserManager<User> users,
    AccountChanges changes, EventRecorder events, TimeProvider clock)
{
    public const string ResetRequestedEvent = "password.reset_requested";
    public const string ConfirmationRequestedEvent = "email.confirmation_requested";
    private static readonly TimeSpan TimeBetweenMails = TimeSpan.FromMinutes(5);

    public Task RequestResetAsync(string organization, string email, CancellationToken cancellationToken) =>
        RequestAsync(
            ResetRequestedEvent, organization, email, user => user.EmailConfirmed && user.PasswordHash is not null,
            cancellationToken);

    public Task RequestConfirmationAsync(string organization, string email, CancellationToken cancellationToken) =>
        RequestAsync(
            ConfirmationRequestedEvent, organization, email, user => !user.EmailConfirmed, cancellationToken);

    public Task ResetAsync(
        string organization, Guid userId, string resetToken, string newPassword, CancellationToken cancellationToken) =>
        UseLinkAsync(organization, userId, async (user, token) =>
        {
            if (!user.EmailConfirmed || user.PasswordHash is null)
            {
                throw InvalidToken();
            }

            var result = await users.ResetPasswordAsync(user, resetToken, newPassword);
            RequireToken(result);
            AccountChanges.RequireAccepted(result);

            // Whoever reads the mailbox has proved more than the attempts at the password that caused the lock.
            // The mailbox proves nothing about the second factor, so those attempts keep counting.
            if (!user.TwoFactorEnabled)
            {
                (await users.SetLockoutEndDateAsync(user, null)).Require();
                (await users.ResetAccessFailedCountAsync(user)).Require();
            }

            await changes.RecordAsync(user, "password.reset", null, token);
        }, cancellationToken);

    public Task ConfirmEmailAsync(
        string organization, Guid userId, string confirmationToken, CancellationToken cancellationToken) =>
        UseLinkAsync(organization, userId, async (user, _) =>
        {
            var result = await users.ConfirmEmailAsync(user, confirmationToken);
            RequireToken(result);
            result.Require();
            events.Audit("email.confirmed", "user", user.Id, user.Id);
        }, cancellationToken);

    private static RejectedException InvalidToken() => new(RejectionKind.Invalid, "auth.token_invalid");

    private static void RequireToken(IdentityResult result)
    {
        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken)))
        {
            throw InvalidToken();
        }
    }

    /// <summary>
    /// Records a request without saying whether the account exists. An unknown person gets the same work under a
    /// random identifier, for which the worker finds nobody.
    /// </summary>
    private async Task RequestAsync(
        string type, string organization, string email, Func<User, bool> isEligible,
        CancellationToken cancellationToken)
    {
        if (await members.FindOrganizationAsync(organization, cancellationToken) is not { } tenantId)
        {
            return;
        }

        var nobody = Guid.CreateVersion7();
        var userId = await members.FindMemberAsync(tenantId, email, cancellationToken) ?? nobody;
        await session.ExecuteAsync(new TenantScope(tenantId, userId), async token =>
        {
            var user = await context.TryLockUserAsync(userId, token);
            var recipient = user is not null && isEligible(user) ? userId : nobody;
            var period = clock.GetUtcNow().Ticks / TimeBetweenMails.Ticks;
            var key = $"{recipient}:{period}";
            if (await context.Outbox.AnyAsync(row => row.Type == type && row.DeduplicationKey == key, token))
            {
                // A repeat costs the same time too. It just has no recipient.
                recipient = nobody;
                key = $"{nobody}:{period}";
            }

            events.Publish(type, key, new AccountEvent(recipient));
            return await context.SaveChangesAsync(token);
        }, cancellationToken);
    }

    private async Task UseLinkAsync(
        string organization, Guid userId, Func<User, CancellationToken, Task> change,
        CancellationToken cancellationToken)
    {
        if (await members.FindOrganizationAsync(organization, cancellationToken) is not { } tenantId)
        {
            throw InvalidToken();
        }

        await session.ExecuteAsync(new TenantScope(tenantId, userId), async token =>
        {
            if (!await context.Memberships.AnyAsync(row => row.UserId == userId && row.IsActive, token))
            {
                throw InvalidToken();
            }

            await change(await context.LockUserAsync(userId, token), token);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }
}
