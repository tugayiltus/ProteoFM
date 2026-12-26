using Microsoft.AspNetCore.Identity;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Signs in with a password kept by ProteoFM.</summary>
public sealed class LocalSignInService(
    ProteoDbContext context, ITenantSession session, SessionService sessions, MemberLookup members,
    CredentialCheck check, IPasswordHasher<User> hasher, EventRecorder events)
{
    private static readonly User Nobody = new() { DisplayName = string.Empty, CreatedAt = default };
    private static readonly Lazy<string> NobodyHash =
        new(() => new PasswordHasher<User>().HashPassword(Nobody, Guid.NewGuid().ToString()));

    /// <returns>
    /// The session key when the result is valid. An unknown account, a wrong password and a locked account look
    /// the same. Only somebody who knows the password learns that a second factor is needed.
    /// </returns>
    public async Task<(CredentialResult Result, string? Key)> SignInAsync(
        string organization, string email, Credentials credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (await members.FindOrganizationAsync(organization, cancellationToken) is not { } tenantId
            || await members.FindMemberAsync(tenantId, email, cancellationToken) is not { } userId)
        {
            // Takes as long as a real check, so that timing does not reveal which accounts exist.
            hasher.VerifyHashedPassword(Nobody, NobodyHash.Value, credentials.Password);
            return (CredentialResult.Invalid, null);
        }

        return await session.ExecuteAsync(new TenantScope(tenantId, userId), async token =>
        {
            var user = await context.LockUserAsync(userId, token);
            if (!user.EmailConfirmed)
            {
                hasher.VerifyHashedPassword(Nobody, NobodyHash.Value, credentials.Password);
                return (CredentialResult.Invalid, null);
            }

            var result = await check.CheckAsync(user, credentials);
            string? key = null;
            if (result == CredentialResult.Valid)
            {
                key = await sessions.StartAsync(tenantId, user.Id, null, token);
            }
            else if (result != CredentialResult.MfaRequired)
            {
                events.Audit("session.rejected", "user", user.Id, actorUserId: null);
            }

            await context.SaveChangesAsync(token);
            return (result, key);
        }, cancellationToken);
    }
}
