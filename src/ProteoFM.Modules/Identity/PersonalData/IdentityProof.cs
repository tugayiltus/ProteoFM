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
    /// <summary>How old a sign-in at an identity provider may be. There is no local password to ask for.</summary>
    public static readonly TimeSpan ProviderSignInLifetime = TimeSpan.FromMinutes(10);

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

        var oldest = clock.GetUtcNow() - ProviderSignInLifetime;
        var isRecent = await session.ExecuteAsync(
            new TenantScope(active.TenantId, active.UserId),
            token => context.Sessions.AnyAsync(row => row.Id == active.Id && row.CreatedAt >= oldest, token),
            cancellationToken);
        return isRecent
            ? IdentityConfirmation.ProviderSignIn
            : throw new RejectedException(RejectionKind.Forbidden, "auth.reauthentication_required");
    }
}
