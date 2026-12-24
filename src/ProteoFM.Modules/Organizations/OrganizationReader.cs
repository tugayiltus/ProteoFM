using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Organizations;

/// <summary>Reads what every member may know about the own organization.</summary>
public sealed class OrganizationReader(ProteoDbContext context, OrganizationAccess access)
{
    public Task<AccountOrganization> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(
            active,
            (_, token) => context.Tenants.Where(row => row.Id == active.TenantId)
                .Select(row => new AccountOrganization(row.Id, row.Slug, row.Name, row.DefaultLocale, row.TimeZone))
                .SingleAsync(token),
            cancellationToken);

    public Task<IReadOnlyList<PermissionScope>> ReadAccessAsync(
        ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(
            active, (grants, _) => Task.FromResult(AccessRules.Summarize(grants)), cancellationToken);
}
