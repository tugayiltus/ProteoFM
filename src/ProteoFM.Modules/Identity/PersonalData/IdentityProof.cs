using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.PersonalData;

/// <summary>
/// Makes sure that the person at the keyboard is the owner of the session, before anything about the own data or
/// the own access happens.
/// </summary>
public sealed class IdentityProof(
    ProteoDbContext context, ITenantSession session, AccountSecurityService security, TimeProvider clock)
{
    internal const string ReauthenticationCode = "auth.reauthentication_required";

    /// <summary>How long ago the identity provider may have asked the person. There is no local password to ask for.</summary>
    public static readonly TimeSpan ProviderSignInLifetime = TimeSpan.FromMinutes(10);

    /// <summary>How far the clock of a provider may be ahead.</summary>
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Runs in a transaction of its own, so that a failed attempt is counted. Comes before the transaction of the
    /// change.
    /// </summary>
    public async Task<IdentityConfirmation> RequireAsync(
        ActiveSession active, Credentials? credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        if (active.ProviderId is null)
        {
            await security.VerifyAsync(
                active, credentials ?? new Credentials(string.Empty, null, null), cancellationToken);
            return IdentityConfirmation.Password;
        }

        var authenticatedAt = await session.ExecuteAsync(
            new TenantScope(active.TenantId, active.UserId),
            token => context.Sessions.Where(row => row.Id == active.Id).Select(row => row.AuthenticatedAt)
                .SingleOrDefaultAsync(token),
            cancellationToken);
        return IsRecent(authenticatedAt, clock.GetUtcNow())
            ? IdentityConfirmation.ProviderSignIn
            : throw ReauthenticationRequired();
    }

    internal static bool IsRecent(DateTimeOffset? authenticatedAt, DateTimeOffset now) =>
        authenticatedAt >= now - ProviderSignInLifetime && authenticatedAt <= now + ClockTolerance;

    /// <summary>One refusal for every reason, so that it does not tell which one it is.</summary>
    internal static RejectedException ReauthenticationRequired() =>
        new(RejectionKind.Forbidden, ReauthenticationCode);
}
