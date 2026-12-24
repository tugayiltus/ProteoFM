using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

public sealed record AccountSecurity(bool HasPassword, bool MfaEnabled, int RecoveryCodesLeft);

/// <summary>What an authenticator app needs. The address is the same key in the form of a QR code.</summary>
public sealed record MfaSetup(string Key, string Uri);

/// <summary>Lets signed-in people change their password and second factor. Each change proves the person again.</summary>
public sealed class AccountSecurityService(
    ProteoDbContext context, ITenantSession session, UserManager<User> users, CredentialCheck check,
    AccountChanges changes, EventRecorder events)
{
    private const int RecoveryCodeCount = 10;
    private const string Issuer = "ProteoFM";

    public Task<AccountSecurity> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        session.ExecuteAsync(ScopeOf(active), async token =>
        {
            var user = await context.Users.AsNoTracking().SingleAsync(row => row.Id == active.UserId, token);
            return new AccountSecurity(
                user.PasswordHash is not null, user.TwoFactorEnabled, await users.CountRecoveryCodesAsync(user));
        }, cancellationToken);

    /// <summary>Proves that the signed-in person knows the local password, and the second factor if there is one.</summary>
    public Task VerifyAsync(ActiveSession active, Credentials credentials, CancellationToken cancellationToken) =>
        ChangeAsync(active, credentials, (_, _) => Task.FromResult(true), cancellationToken);

    public Task ChangePasswordAsync(
        ActiveSession active, Credentials credentials, string newPassword, CancellationToken cancellationToken) =>
        ChangeAsync(active, credentials, async (user, token) =>
        {
            AccountChanges.RequireAccepted(
                await users.ChangePasswordAsync(user, credentials.Password, newPassword));
            await changes.RecordAsync(user, "password.changed", active.Id, token);
            return true;
        }, cancellationToken);

    /// <summary>Creates a key. It has no effect until <see cref="EnableMfaAsync"/> proves that the app has it.</summary>
    public Task<MfaSetup> SetUpMfaAsync(
        ActiveSession active, Credentials credentials, CancellationToken cancellationToken) =>
        ChangeAsync(active, credentials, async (user, _) =>
        {
            RequireMfa(user, isEnabled: false);
            (await users.ResetAuthenticatorKeyAsync(user)).Require();
            var key = (await users.GetAuthenticatorKeyAsync(user))!;
            var label = Uri.EscapeDataString($"{Issuer}:{user.Email}");
            return new MfaSetup(key, $"otpauth://totp/{label}?secret={key}&issuer={Issuer}&digits=6");
        }, cancellationToken);

    /// <returns>The recovery codes. They cannot be shown again.</returns>
    public async Task<IReadOnlyList<string>> EnableMfaAsync(
        ActiveSession active, string code, CancellationToken cancellationToken)
    {
        var codes = await session.ExecuteAsync(ScopeOf(active), async token =>
        {
            var user = await context.LockUserAsync(active.UserId, token);
            RequireMfa(user, isEnabled: false);
            IReadOnlyList<string>? created = null;
            if (await check.CheckFirstCodeAsync(user, code))
            {
                (await users.SetTwoFactorEnabledAsync(user, enabled: true)).Require();
                created = await CreateRecoveryCodesAsync(user);
                await changes.RecordAsync(user, "mfa.enabled", active.Id, token);
            }
            else
            {
                events.Audit("account.verification_failed", "user", user.Id, user.Id);
            }

            await context.SaveChangesAsync(token);
            return created;
        }, cancellationToken);

        // Thrown after the commit, like in ChangeAsync.
        return codes ?? throw new RejectedException(RejectionKind.Invalid, "auth.mfa_invalid");
    }

    public Task DisableMfaAsync(ActiveSession active, Credentials credentials, CancellationToken cancellationToken) =>
        ChangeAsync(active, credentials, async (user, token) =>
        {
            RequireMfa(user, isEnabled: true);
            (await users.SetTwoFactorEnabledAsync(user, enabled: false)).Require();
            (await users.ResetAuthenticatorKeyAsync(user)).Require();
            await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 0);
            await changes.RecordAsync(user, "mfa.disabled", active.Id, token);
            return true;
        }, cancellationToken);

    public Task<IReadOnlyList<string>> ReplaceRecoveryCodesAsync(
        ActiveSession active, Credentials credentials, CancellationToken cancellationToken) =>
        ChangeAsync(active, credentials, async (user, token) =>
        {
            RequireMfa(user, isEnabled: true);
            var codes = await CreateRecoveryCodesAsync(user);
            await changes.RecordAsync(user, "mfa.recovery_codes_replaced", active.Id, token);
            return codes;
        }, cancellationToken);

    private static TenantScope ScopeOf(ActiveSession active)
    {
        ArgumentNullException.ThrowIfNull(active);
        return new TenantScope(active.TenantId, active.UserId);
    }

    private static void RequireMfa(User user, bool isEnabled)
    {
        if (user.TwoFactorEnabled != isEnabled)
        {
            throw new RejectedException(
                RejectionKind.Conflict, isEnabled ? "mfa.not_enabled" : "mfa.already_enabled");
        }
    }

    private async Task<IReadOnlyList<string>> CreateRecoveryCodesAsync(User user) =>
        [.. (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount))!];

    private async Task<T> ChangeAsync<T>(
        ActiveSession active, Credentials credentials, Func<User, CancellationToken, Task<T>> change,
        CancellationToken cancellationToken)
    {
        var (result, value) = await session.ExecuteAsync(ScopeOf(active), async token =>
        {
            var user = await context.LockUserAsync(active.UserId, token);
            var result = await check.CheckAsync(user, credentials);
            var value = default(T);
            if (result == CredentialResult.Valid)
            {
                value = await change(user, token);
            }
            else
            {
                events.Audit("account.verification_failed", "user", user.Id, user.Id);
            }

            await context.SaveChangesAsync(token);
            return (result, value);
        }, cancellationToken);

        // Thrown after the commit. A rollback would forget the failed attempt.
        return result switch
        {
            CredentialResult.Valid => value!,
            CredentialResult.MfaRequired => throw new RejectedException(RejectionKind.Invalid, "auth.mfa_required"),
            CredentialResult.MfaInvalid => throw new RejectedException(RejectionKind.Invalid, "auth.mfa_invalid"),
            _ => throw new RejectedException(RejectionKind.Invalid, "auth.verification_failed"),
        };
    }
}
