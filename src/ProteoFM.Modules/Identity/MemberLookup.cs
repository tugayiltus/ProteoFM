using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>
/// Finds a local account from what a person types before sign-in. Nothing in the database has a zero character, so such a
/// name finds nobody.
/// </summary>
public sealed class MemberLookup(ProteoDbContext context, ITenantSession session, UserManager<User> users)
{
    public Task<Guid?> FindOrganizationAsync(string slug, CancellationToken cancellationToken) =>
        !FieldChecks.CanBeStored(slug)
            ? Task.FromResult<Guid?>(null)
            : session.LookUpAsync(
                LookupKey.OrganizationSlug(slug),
                token => context.Tenants.Where(row => row.Slug == slug).Select(row => (Guid?)row.Id)
                    .SingleOrDefaultAsync(token),
                cancellationToken);

    public Task<Guid?> FindMemberAsync(Guid tenantId, string email, CancellationToken cancellationToken)
    {
        if (!FieldChecks.CanBeStored(email))
        {
            return Task.FromResult<Guid?>(null);
        }

        var name = users.NormalizeName(email);
        return session.ExecuteAsync(
            new TenantScope(tenantId, null),
            token => context.MemberProfiles
                .Where(row => row.NormalizedUserName == name
                    && context.Memberships.Any(member => member.UserId == row.UserId && member.IsActive))
                .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(token),
            cancellationToken);
    }
}
