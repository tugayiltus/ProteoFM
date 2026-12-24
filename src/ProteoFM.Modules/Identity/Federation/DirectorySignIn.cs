using System.Threading.RateLimiting;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>
/// Slows down guessing at one directory account, whichever addresses the attempts come from. It also keeps
/// strangers from locking the account in the directory itself. Every instance counts for itself.
/// </summary>
public sealed class DirectoryLoginLimit : IDisposable
{
    private const int Attempts = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(
        key => RateLimitPartition.GetFixedWindowLimiter(
            key, _ => new FixedWindowRateLimiterOptions { PermitLimit = Attempts, Window = Window }));

    public bool TryEnter(Guid providerId, string login)
    {
        ArgumentNullException.ThrowIfNull(login);
        using var lease = limiter.AttemptAcquire($"{providerId}:{login.ToUpperInvariant()}");
        return lease.IsAcquired;
    }

    public void Dispose() => limiter.Dispose();
}

/// <summary>Sign-in with a login and a password of an organization's LDAP directory.</summary>
public sealed class DirectorySignIn(
    ProviderDirectory providers, ProviderSecrets secrets, LdapDirectory directory, DirectoryLoginLimit limit,
    FederatedSignIn signIn, AccountSecurityService security)
{
    public const string InvalidCredentials = "auth.invalid_credentials";
    public const string TooManyAttempts = "rate_limited";
    private const int MaxLoginLength = 256;
    private const int MaxPasswordLength = 256;

    /// <returns>The key of the new session, or the code of the problem.</returns>
    public async Task<(string? Key, string? Error)> SignInAsync(
        Guid providerId, string? login, Credentials credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (await FindAsync(providerId, cancellationToken) is not { } provider)
        {
            return (null, FederatedSignIn.Unavailable);
        }

        var (identity, error) = await VerifyAsync(provider, login, credentials.Password, cancellationToken);
        if (identity is null)
        {
            return (null, error);
        }

        // A directory proves a password only, unlike an OpenID Connect provider with a second factor of its own.
        return await signIn.CheckSecondFactorAsync(
            provider, identity, credentials.Code, credentials.RecoveryCode, cancellationToken) switch
        {
            CredentialResult.Valid => await signIn.SignInAsync(provider, identity, cancellationToken),
            CredentialResult.MfaRequired => (null, "auth.mfa_required"),
            CredentialResult.MfaInvalid => (null, "auth.mfa_invalid"),
            _ => (null, InvalidCredentials),
        };
    }

    /// <summary>Links the directory account to the signed-in person, who proves both accounts.</summary>
    /// <returns>The code of the problem, or null.</returns>
    public async Task<string?> LinkAsync(
        ActiveSession active, Guid providerId, Credentials credentials, string? login, string? password,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        if (await FindAsync(providerId, cancellationToken) is not { } provider || provider.TenantId != active.TenantId)
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }

        await security.VerifyAsync(active, credentials, cancellationToken);
        var (identity, error) = await VerifyAsync(provider, login, password, cancellationToken);
        return identity is null ? error : await signIn.LinkAsync(active, provider, identity, cancellationToken);
    }

    private async Task<FederatedProvider?> FindAsync(Guid providerId, CancellationToken cancellationToken) =>
        await providers.FindAsync(providerId, cancellationToken) is
        { IsEnabled: true, Kind: AuthProviderKind.Ldap, ProtectedSecret: not null } provider
            ? provider
            : null;

    private async Task<(ProvenIdentity? Identity, string? Error)> VerifyAsync(
        FederatedProvider provider, string? login, string? password, CancellationToken cancellationToken)
    {
        var name = login?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > MaxLoginLength || name.Contains('\0', StringComparison.Ordinal)
            || !LdapDirectory.IsPassword(password) || password.Length > MaxPasswordLength)
        {
            return (null, InvalidCredentials);
        }

        if (!limit.TryEnter(provider.Id, $"login:{name}"))
        {
            return (null, TooManyAttempts);
        }

        try
        {
            var identity = await directory.VerifyAsync(
                provider, secrets.Unprotect(provider.TenantId, provider.Id, provider.ProtectedSecret!), name, password,
                subject => limit.TryEnter(provider.Id, $"subject:{subject}"), cancellationToken);
            return (identity, identity is null ? InvalidCredentials : null);
        }
        catch (LdapUnavailableException)
        {
            // The directory has logged the reason. No other provider is asked instead.
            return (null, FederatedSignIn.Unavailable);
        }
    }
}
