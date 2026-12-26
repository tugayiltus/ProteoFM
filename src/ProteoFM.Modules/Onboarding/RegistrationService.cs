using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Onboarding;

/// <param name="IsOpen">Whether people can open organizations in this installation.</param>
public sealed record RegistrationStatus(bool IsOpen);

/// <param name="Email">The address that the message goes to.</param>
/// <param name="Locale">The language of the message, and of a new account.</param>
public sealed record RegistrationRequest(string Email, string Locale);

/// <param name="Code">The secret from the message.</param>
public sealed record RegistrationCode(string Code);

/// <param name="HasAccount">Whether the confirmed address has an account already.</param>
public sealed record RegistrationPreview(string Email, bool HasAccount);

/// <param name="Code">The secret from the message.</param>
/// <param name="DisplayName">The name of a person without an account.</param>
/// <param name="Password">The password of the account: a new one, or the present one as proof.</param>
/// <param name="MfaCode">The code of the authenticator app, when the account asks for it.</param>
/// <param name="RecoveryCode">Takes the place of the code.</param>
public sealed record RegistrationConfirmation(
    string Code, string? DisplayName, string? Password, string? MfaCode = null, string? RecoveryCode = null);

/// <param name="UserId">The person whose address is confirmed.</param>
/// <param name="Key">The key for the cookie.</param>
public sealed record ConfirmedPerson(Guid UserId, string Key);

/// <summary>
/// Confirms the email address of a person who belongs to no organization yet. Only the holder of the message learns
/// whether the address has an account.
/// </summary>
public sealed class RegistrationService(
    ProteoDbContext context, ITenantSession session, UserManager<User> users, NewAccounts accounts,
    CredentialCheck credentials, OnboardingAccess access, IOptions<OnboardingOptions> options, TimeProvider clock)
{
    public RegistrationStatus ReadStatus() => new(options.Value.Enabled);

    /// <summary>The answer is the same for every address. So is the message, and the worker writes it later.</summary>
    public async Task RequestAsync(RegistrationRequest input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        access.RequireOpen();
        var email = Validate(input);
        var normalized = users.NormalizeEmail(email)!;
        await session.LookUpAsync(LookupKey.RegistrationAddress(normalized), async token =>
        {
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({"registration:" + normalized}, 0))", token);
            var now = clock.GetUtcNow();
            var quietSince = now - Registration.MailInterval;
            var earlier = context.Registrations.Where(row => row.NormalizedEmail == normalized);
            if (await earlier.AnyAsync(row => row.CreatedAt > quietSince, token))
            {
                return false;
            }

            await earlier.ExecuteDeleteAsync(token);
            context.Add(new Registration
            {
                Id = Guid.CreateVersion7(),
                Email = email,
                NormalizedEmail = normalized,
                Locale = input.Locale,
                NextMailAt = now,
                CreatedAt = now,
                ExpiresAt = now + Registration.Lifetime,
            });
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    public async Task<RegistrationPreview> PreviewAsync(string? code, CancellationToken cancellationToken)
    {
        access.RequireOpen();
        var found = await FindAsync(LinkCode.Hash(code ?? string.Empty), cancellationToken);
        return new RegistrationPreview(found.Email, found.AccountId is not null);
    }

    /// <summary>
    /// Creates the account when there is none, and starts the short time to open an organization. An existing account
    /// proves its password as well: the mailbox alone opens nothing that a sign-in protects.
    /// </summary>
    public async Task<ConfirmedPerson> ConfirmAsync(RegistrationConfirmation input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        access.RequireOpen();
        var hash = LinkCode.Hash(input.Code ?? string.Empty);
        var found = await FindAsync(hash, cancellationToken);
        var userId = found.AccountId ?? Guid.CreateVersion7();
        string? key = null;
        var result = await session.ExecuteAsync(OnboardingAccess.WithoutOrganization(userId), async token =>
        {
            if (found.AccountId is not null)
            {
                // A wrong password returns instead of throwing, so that the failure is counted.
                var check = await credentials.CheckAsync(
                    await context.LockUserAsync(userId, token),
                    new Credentials(input.Password ?? string.Empty, input.MfaCode, input.RecoveryCode));
                if (check != CredentialResult.Valid)
                {
                    return check;
                }
            }

            await context.UseLookupAsync(LookupKey.RegistrationAddress(found.NormalizedEmail), token);
            var now = clock.GetUtcNow();

            // The first of two requests with one code deletes the row, so the second one finds nothing.
            if (await context.Registrations.Where(row => row.CodeHash == hash && row.ExpiresAt > now)
                .ExecuteDeleteAsync(token) == 0)
            {
                throw Invalid();
            }

            if (found.AccountId is null)
            {
                var user = await accounts.CreateAsync(
                    userId, found.Email, input.DisplayName, input.Password, "version.conflict");
                user.Locale = found.Locale;
            }

            key = await access.StartAsync(userId, token);
            await context.SaveChangesAsync(token);
            return CredentialResult.Valid;
        }, cancellationToken);
        return result switch
        {
            CredentialResult.Valid => new ConfirmedPerson(userId, key!),
            CredentialResult.MfaRequired => throw new RejectedException(RejectionKind.Invalid, "auth.mfa_required"),
            CredentialResult.MfaInvalid => throw new RejectedException(RejectionKind.Invalid, "auth.mfa_invalid"),
            _ => throw new RejectedException(RejectionKind.Invalid, "auth.verification_failed"),
        };
    }

    private static RejectedException Invalid() => new(RejectionKind.Invalid, "registration.invalid");

    private static string Validate(RegistrationRequest input)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("email", email, Lengths.Email);
        if (errors.Count == 0 && !(MailAddress.TryCreate(email, out var parsed) && parsed.Address == email))
        {
            errors["email"] = ["not_supported"];
        }

        if (input.Locale is null || !Languages.IsSupported(input.Locale))
        {
            errors["locale"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return email;
    }

    private Task<FoundRegistration> FindAsync(byte[] hash, CancellationToken cancellationToken) =>
        session.LookUpAsync(LookupKey.RegistrationCodeHash(hash), async token =>
        {
            var now = clock.GetUtcNow();
            return await context.Registrations.Where(row => row.CodeHash == hash && row.ExpiresAt > now)
                .Select(row => new FoundRegistration(
                    row.Email, row.NormalizedEmail, row.Locale,
                    context.Users.Where(user => user.NormalizedUserName == row.NormalizedEmail)
                        .Select(user => (Guid?)user.Id).SingleOrDefault()))
                .SingleOrDefaultAsync(token) ?? throw Invalid();
        }, cancellationToken);

    private sealed record FoundRegistration(string Email, string NormalizedEmail, string Locale, Guid? AccountId);
}
