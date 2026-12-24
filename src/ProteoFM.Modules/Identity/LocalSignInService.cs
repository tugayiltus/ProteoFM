using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Signs in with a password kept by ProteoFM.</summary>
public sealed class LocalSignInService(
    ProteoDbContext context, ITenantSession session, SessionService sessions, UserManager<User> users,
    TimeProvider clock)
{
    private static readonly User Nobody = new() { DisplayName = string.Empty, CreatedAt = default };
    private static readonly Lazy<string> NobodyHash =
        new(() => new PasswordHasher<User>().HashPassword(Nobody, Guid.NewGuid().ToString()));

    /// <returns>The session key, or null without a reason: every rejection looks the same to the caller.</returns>
    public async Task<string?> SignInAsync(
        string organization, string email, string password, CancellationToken cancellationToken)
    {
        if (await FindMemberAsync(organization, email, cancellationToken) is not { } member)
        {
            // Takes as long as a real check, so that timing does not reveal which accounts exist.
            users.PasswordHasher.VerifyHashedPassword(Nobody, NobodyHash.Value, password);
            return null;
        }

        return await session.ExecuteAsync(member, async token =>
        {
            // Parallel attempts wait here. Otherwise they would overwrite each other's failure count.
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM identity.users WHERE id = {member.UserId} FOR UPDATE", token);
            var user = await context.Users.SingleAsync(row => row.Id == member.UserId, token);
            var isValid = await users.CheckPasswordAsync(user, password);
            if (await users.IsLockedOutAsync(user) || !user.EmailConfirmed)
            {
                return null;
            }

            if (!isValid)
            {
                Require(await users.AccessFailedAsync(user));
                AddRejection(member.TenantId, user.Id);
                await context.SaveChangesAsync(token);
                return null;
            }

            Require(await users.ResetAccessFailedCountAsync(user));
            var key = sessions.Start(member.TenantId, user.Id, null);
            await context.SaveChangesAsync(token);
            return key;
        }, cancellationToken);
    }

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"The account could not be saved: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }

    private async Task<TenantScope?> FindMemberAsync(
        string organization, string email, CancellationToken cancellationToken)
    {
        var tenantId = await session.LookUpAsync(
            LookupKey.OrganizationSlug(organization),
            token => context.Tenants.Where(row => row.Slug == organization)
                .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(token),
            cancellationToken);
        if (tenantId is not { } id)
        {
            return null;
        }

        var name = users.NormalizeName(email);
        var userId = await session.ExecuteAsync(
            new TenantScope(id, null),
            token => context.MemberProfiles
                .Where(row => row.NormalizedUserName == name
                    && context.Memberships.Any(member => member.UserId == row.UserId && member.IsActive))
                .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(token),
            cancellationToken);
        return userId is null ? null : new TenantScope(id, userId);
    }

    private void AddRejection(Guid tenantId, Guid userId) => context.Add(new AuditEvent
    {
        Id = Guid.CreateVersion7(),
        TenantId = tenantId,
        Action = "session.rejected",
        SubjectType = "user",
        SubjectId = userId,
        OccurredAt = clock.GetUtcNow(),
    });
}
