using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Runs work for a signed-in person after checking a permission in the same transaction.</summary>
public sealed class OrganizationAccess(ProteoDbContext context, ITenantSession session)
{
    /// <summary>For actions that need the permission in the whole organization.</summary>
    public Task<T> ExecuteAsync<T>(
        ActiveSession active, Permission permission, Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return ExecuteAsync(
            active, permission,
            (scope, token) => scope.IsWholeOrganization ? work(token) : throw Forbidden(), cancellationToken);
    }

    /// <summary>For actions on facilities. The work has to respect the scope that it receives.</summary>
    public Task<T> ExecuteAsync<T>(
        ActiveSession active, Permission permission, Func<AccessScope, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return ExecuteForMemberAsync(
            active,
            (grants, token) => AccessRules.ScopeOf(grants, permission) is { } scope
                ? work(scope, token)
                : throw Forbidden(),
            cancellationToken);
    }

    /// <summary>For actions that depend on more than one permission, or on none.</summary>
    public Task<T> ExecuteForMemberAsync<T>(
        ActiveSession active, Func<IReadOnlyCollection<Grant>, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(work);

        // The vendor of a membership never changes, so the session of this request knows it (ADR-0063).
        if (active.VendorId is not null)
        {
            throw Forbidden();
        }

        return session.ExecuteAsync(
            new TenantScope(active.TenantId, active.UserId),
            async token => await work(await context.ReadGrantsAsync(active.UserId, token), token),
            cancellationToken);
    }

    /// <summary>
    /// For the vendor portal only. The database knows the vendor during the work, so it hides the records of others too.
    /// </summary>
    internal Task<T> ExecuteForVendorAsync<T>(
        ActiveSession active, Func<Guid, CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        active.VendorId is { } vendorId
            ? session.ExecuteAsync(
                new TenantScope(active.TenantId, active.UserId, vendorId), token => work(vendorId, token),
                cancellationToken)
            : throw Forbidden();

    /// <summary>
    /// Makes changes that span several records of one organization wait for each other. Has to run inside the work of
    /// this class. The rights are read again after the wait, because the change before may have ended them.
    /// </summary>
    internal async Task<AccessScope> LockAsync(
        ActiveSession active, Permission permission, CancellationToken cancellationToken)
    {
        await context.LockTenantAsync(active.TenantId, cancellationToken);
        return AccessRules.ScopeOf(await context.ReadGrantsAsync(active.UserId, cancellationToken), permission)
            ?? throw Forbidden();
    }

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");
}

internal static class GrantQueries
{
    /// <summary>Holds the organization until the transaction ends.</summary>
    public static Task LockTenantAsync(
        this ProteoDbContext context, Guid tenantId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM platform.tenants WHERE id = {tenantId} FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    /// Reads the grants and keeps them as they are until the transaction ends. Whoever changes a member holds the
    /// organization alone, those who only depend on the grants share it. Comes before the lock of any other record.
    /// </summary>
    public static async Task<List<Grant>> HoldGrantsAsync(
        this ProteoDbContext context, ActiveSession active, CancellationToken cancellationToken)
    {
        await context.ShareTenantAsync(active.TenantId, cancellationToken);
        return await context.ReadGrantsAsync(active.UserId, cancellationToken);
    }

    /// <summary>Holds the organization together with other writers. Whoever holds it alone waits for all of them.</summary>
    public static Task ShareTenantAsync(
        this ProteoDbContext context, Guid tenantId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM platform.tenants WHERE id = {tenantId} FOR SHARE", cancellationToken);

    /// <summary>Reads the grants of the active membership in the current organization.</summary>
    public static Task<List<Grant>> ReadGrantsAsync(
        this ProteoDbContext context, Guid userId, CancellationToken cancellationToken) =>
        context.RoleAssignments
            .Where(row => context.Memberships.Any(member =>
                member.Id == row.MembershipId && member.UserId == userId && member.IsActive))
            .Select(row => new Grant(row.Role, row.FacilityId)).ToListAsync(cancellationToken);
}
