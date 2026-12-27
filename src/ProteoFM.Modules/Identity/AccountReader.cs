using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Identity;

public sealed record AccountUser(Guid Id, string DisplayName, string? Email, string? Locale, string? TimeZone);

public sealed record AccountOrganization(Guid Id, string Slug, string Name, string DefaultLocale, string TimeZone);

/// <summary>A permission and where it applies. No list means the whole organization.</summary>
public sealed record PermissionScope(Permission Permission, IReadOnlyList<Guid>? FacilityIds);

/// <summary>The identity provider that the person signed in with.</summary>
public sealed record AccountProvider(Guid Id, AuthProviderKind Kind, string Name);

/// <param name="Provider">Nothing after a sign-in with a local password.</param>
/// <param name="LogoId">Changes with the logo of the organization. Null means that there is none to show.</param>
/// <param name="VendorId">The vendor of a person from outside, who has the vendor portal and nothing else.</param>
/// <param name="StatusNames">The own names of the states of work. A state without one is not in the list.</param>
public sealed record Account(
    AccountUser User, AccountOrganization Organization, IReadOnlyList<AccountOrganization> Organizations,
    IReadOnlyList<PermissionScope> Permissions, AccountProvider? Provider, Guid? LogoId,
    Guid? VendorId = null, IReadOnlyList<StatusNames>? StatusNames = null);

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
                .OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Select(row => new AccountOrganization(row.Id, row.Slug, row.Name, row.DefaultLocale, row.TimeZone))
                .ToListAsync(token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            var provider = await context.AuthProviders.Where(row => row.Id == active.ProviderId)
                .Select(row => new AccountProvider(row.Id, row.Kind, row.Name))
                .SingleOrDefaultAsync(token);
            var logoId = await context.Files.Where(row => row.Purpose == FilePurpose.Logo && row.ScanState == FileScanState.Clean)
                .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(token);
            return new Account(
                user, organizations.Single(row => row.Id == active.TenantId), organizations, AccessRules.Summarize(grants),
                provider, logoId, active.VendorId, await context.ReadStatusNamesAsync(token));
        }, cancellationToken);
    }
}
