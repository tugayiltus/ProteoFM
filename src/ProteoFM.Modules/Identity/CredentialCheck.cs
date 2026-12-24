using Microsoft.AspNetCore.Identity;

namespace ProteoFM.Modules.Identity;

/// <summary>What a person enters to prove who they are.</summary>
public sealed record Credentials(string Password, string? Code, string? RecoveryCode);

public enum CredentialResult
{
    Valid,
    Invalid,
    MfaRequired,
    MfaInvalid,
}

/// <summary>
/// Checks a password and, when it is switched on, the second factor. The caller holds the lock on the
/// account row, so that parallel attempts cannot hide failures or use one code twice.
/// </summary>
public sealed class CredentialCheck(UserManager<User> users)
{
    private const int CodeLength = 6;
    private const string TokenProvider = "ProteoFM";
    private const string UsedCodes = "UsedCodes";

    // Identity accepts the codes of five time steps, so five used codes cover everything that is still valid.
    private const int RememberedCodes = 5;

    public async Task<CredentialResult> CheckAsync(User user, Credentials credentials)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(credentials);
        var isPasswordValid = await users.CheckPasswordAsync(user, credentials.Password);
        if (await users.IsLockedOutAsync(user))
        {
            return CredentialResult.Invalid;
        }

        if (!isPasswordValid)
        {
            (await users.AccessFailedAsync(user)).Require();
            return CredentialResult.Invalid;
        }

        var result = await CheckSecondFactorAsync(user, credentials.Code, credentials.RecoveryCode);
        if (result == CredentialResult.Valid)
        {
            (await users.ResetAccessFailedCountAsync(user)).Require();
        }

        return result;
    }

    /// <summary>
    /// Checks the second factor, if it is on, of somebody whose password is proven. Wrong codes count like wrong
    /// passwords.
    /// </summary>
    public async Task<CredentialResult> CheckSecondFactorAsync(User user, string? code, string? recoveryCode)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.TwoFactorEnabled)
        {
            if (await users.IsLockedOutAsync(user))
            {
                return CredentialResult.Invalid;
            }

            if (code is null && recoveryCode is null)
            {
                return CredentialResult.MfaRequired;
            }

            if (!await IsSecondFactorValidAsync(user, code, recoveryCode))
            {
                (await users.AccessFailedAsync(user)).Require();
                return CredentialResult.MfaInvalid;
            }

            (await users.ResetAccessFailedCountAsync(user)).Require();
        }

        return CredentialResult.Valid;
    }

    /// <summary>Checks the first code of a new authenticator app. Wrong codes count like wrong passwords.</summary>
    public async Task<bool> CheckFirstCodeAsync(User user, string code)
    {
        if (await users.IsLockedOutAsync(user))
        {
            return false;
        }

        if (await UseCodeAsync(user, code))
        {
            return true;
        }

        (await users.AccessFailedAsync(user)).Require();
        return false;
    }

    /// <summary>Accepts each code of the authenticator app once.</summary>
    private async Task<bool> UseCodeAsync(User user, string code)
    {
        var digits = code.Replace(" ", string.Empty, StringComparison.Ordinal);

        // Identity also reads "+123456" or "0123456", which would get a used code past the list below.
        if (digits.Length != CodeLength || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        var used = (await users.GetAuthenticationTokenAsync(user, TokenProvider, UsedCodes))?.Split(';') ?? [];
        if (used.Contains(digits)
            || !await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, digits))
        {
            return false;
        }

        var remembered = string.Join(';', used.Prepend(digits).Take(RememberedCodes));
        (await users.SetAuthenticationTokenAsync(user, TokenProvider, UsedCodes, remembered)).Require();
        return true;
    }

    private async Task<bool> IsSecondFactorValidAsync(User user, string? code, string? recoveryCode)
    {
        if (code is not null)
        {
            return await UseCodeAsync(user, code);
        }

        var normalized = recoveryCode?.Trim().ToUpperInvariant();
        return !string.IsNullOrEmpty(normalized)
            && (await users.RedeemTwoFactorRecoveryCodeAsync(user, normalized)).Succeeded;
    }
}

internal static class IdentityResults
{
    /// <summary>Stops when Identity refuses a change that has no reason to fail.</summary>
    public static void Require(this IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"The account could not be saved: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }
}
