using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>Finds a local account from what a person types before sign-in.</summary>
public sealed class MemberLookup(ProteoDbContext context, ITenantSession session, UserManager<User> users)
{
    public Task<Guid?> FindOrganizationAsync(string slug, CancellationToken cancellationToken) =>
        session.LookUpAsync(
            LookupKey.OrganizationSlug(slug),
            token => context.Tenants.Where(row => row.Slug == slug).Select(row => (Guid?)row.Id)
                .SingleOrDefaultAsync(token),
            cancellationToken);

    public Task<Guid?> FindMemberAsync(Guid tenantId, string email, CancellationToken cancellationToken)
    {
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
