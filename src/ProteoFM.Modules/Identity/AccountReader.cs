using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

public sealed record AccountUser(Guid Id, string DisplayName, string? Email, string? Locale, string? TimeZone);

public sealed record AccountOrganization(Guid Id, string Slug, string Name, string DefaultLocale, string TimeZone);

/// <summary>A permission and where it applies. No list means the whole organization.</summary>
public sealed record PermissionScope(Permission Permission, IReadOnlyList<Guid>? FacilityIds);

/// <summary>The identity provider that the person signed in with.</summary>
public sealed record AccountProvider(Guid Id, AuthProviderKind Kind, string Name);

/// <param name="Provider">Nothing after a sign-in with a local password.</param>
public sealed record Account(
    AccountUser User, AccountOrganization Organization, IReadOnlyList<AccountOrganization> Organizations,
    IReadOnlyList<PermissionScope> Permissions, AccountProvider? Provider);

/// <summary>Reads the signed-in person with their organizations and permissions.</summary>
public sealed class AccountReader(ProteoDbContext context, ITenantSession session)
{
    public Task<Account> ReadAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            var user = await context.Users.Where(row => row.Id == active.UserId)
                .Select(row => new AccountUser(row.Id, row.DisplayName, row.Email, row.Locale, row.TimeZone))
                .SingleAsync(token);
            var organizations = await context.Memberships.IgnoreQueryFilters()
                .Where(row => row.UserId == active.UserId && row.IsActive
                    // An identity provider vouches for the person in its own organization only.
                    && (active.ProviderId == null || row.TenantId == active.TenantId))
                .Join(context.Tenants, row => row.TenantId, row => row.Id, (_, tenant) => tenant)
                .OrderBy(row => row.Name).ThenBy(row => row.Id)
                .Select(row => new AccountOrganization(row.Id, row.Slug, row.Name, row.DefaultLocale, row.TimeZone))
                .ToListAsync(token);
            var grants = await context.RoleAssignments
                .Where(row => context.Memberships.Any(member =>
                    member.Id == row.MembershipId && member.UserId == active.UserId && member.IsActive))
                .Select(row => new Grant(row.Role, row.FacilityId))
                .ToListAsync(token);
            var provider = await context.AuthProviders.Where(row => row.Id == active.ProviderId)
                .Select(row => new AccountProvider(row.Id, row.Kind, row.Name))
                .SingleOrDefaultAsync(token);
            return new Account(
                user, organizations.Single(row => row.Id == active.TenantId), organizations, Summarize(grants),
                provider);
        }, cancellationToken);
    }

    private static List<PermissionScope> Summarize(List<Grant> grants)
    {
        var facilities = grants.Select(grant => grant.FacilityId).OfType<Guid>().Distinct().Order().ToList();
        var permissions = new List<PermissionScope>();
        foreach (var permission in Enum.GetValues<Permission>())
        {
            if (AccessRules.IsAllowed(grants, permission, null))
            {
                permissions.Add(new PermissionScope(permission, null));
                continue;
            }

            var allowed = facilities.Where(id => AccessRules.IsAllowed(grants, permission, id)).ToList();
            if (allowed.Count > 0)
            {
                permissions.Add(new PermissionScope(permission, allowed));
            }
        }

        return permissions;
    }
}
