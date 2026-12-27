using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Vendors;

/// <summary>Which vendors a person of the organization reads and changes, and which contracts and jobs are open.</summary>
internal static class VendorQueries
{
    /// <summary>The vendors that work at one of the sites.</summary>
    public static IQueryable<Vendor> VendorsIn(this ProteoDbContext context, AccessScope scope) =>
        scope.FacilityIds is { } facilities
            ? context.Vendors.Where(row => context.VendorSites.Any(
                site => site.VendorId == row.Id && facilities.Contains(site.FacilityId)))
            : context.Vendors;

    /// <summary>
    /// Whether the grants show this vendor at the site. A record that names a vendor refuses a hidden one like an unknown one.
    /// </summary>
    public static async Task<bool> SeesVendorAsync(
        this ProteoDbContext context, IReadOnlyCollection<AccessGrant> grants, Guid vendorId, Guid facilityId,
        CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(grants, Permission.ViewVendors) is { } scope && scope.Includes(facilityId)
        && await context.VendorsIn(scope.IsWholeOrganization ? scope : new AccessScope([facilityId]))
            .AnyAsync(row => row.Id == vendorId, cancellationToken);

    /// <summary>
    /// A vendor is one record for all its sites. So only somebody who may change vendors at each of them changes it.
    /// </summary>
    public static async Task<bool> ManagesVendorAsync(
        this ProteoDbContext context, AccessScope scope, Guid vendorId, CancellationToken cancellationToken)
    {
        var sites = await context.VendorSites.Where(row => row.VendorId == vendorId)
            .Select(row => row.FacilityId).ToListAsync(cancellationToken);
        return sites.Count > 0 && sites.All(site => scope.Includes(site));
    }

    /// <summary>Whoever sees the vendor but may not change it learns that. For everybody else it does not exist.</summary>
    public static async Task<Vendor> LockVendorAsync(
        this ProteoDbContext context, AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var vendor = await context.Vendors.FromSql($"SELECT * FROM org.vendors WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (vendor is null || !await context.VendorsIn(scope).AnyAsync(row => row.Id == id, cancellationToken))
        {
            throw VendorRefusals.NotFound();
        }

        return await context.ManagesVendorAsync(scope, id, cancellationToken) ? vendor : throw VendorRefusals.Forbidden();
    }

    /// <summary>Comes after the lock of the work, for the organization and for the vendor alike.</summary>
    public static async Task<VendorJob> LockVendorJobAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        await context.VendorJobs.FromSql($"SELECT * FROM org.vendor_jobs WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken) ?? throw VendorRefusals.NotFound();

    /// <summary>A contract holds for all sites of a vendor, so its days are days at the organization.</summary>
    public static async Task<TimeZoneInfo> FindOrganizationZoneAsync(
        this ProteoDbContext context, CancellationToken cancellationToken) =>
        TimeZoneInfo.FindSystemTimeZoneById(
            await context.Tenants.Select(row => row.TimeZone).SingleAsync(cancellationToken));

    public static async Task<DateOnly> TodayAsync(
        this ProteoDbContext context, TimeProvider clock, CancellationToken cancellationToken) =>
        (await context.FindOrganizationZoneAsync(cancellationToken)).DayOf(clock.GetUtcNow());

    /// <summary>The contracts under which a vendor may work on this day. The first and the last day count.</summary>
    public static IQueryable<VendorContract> ContractsOn(this ProteoDbContext context, DateOnly today) =>
        context.VendorContracts.Where(row => row.EndedAt == null && row.StartsOn <= today && row.EndsOn >= today);

    /// <summary>
    /// The work that a vendor may have. What ended is not work any more, and what became sensitive after it was given
    /// away is closed for people from outside at once (ADR-0063).
    /// </summary>
    public static IQueryable<WorkOrder> WorkForVendors(this ProteoDbContext context) => context.WorkOrders.Where(row =>
        row.Status != WorkOrderStatus.Closed && row.Status != WorkOrderStatus.Cancelled
        && row.Status != WorkOrderStatus.Rejected && row.Status != WorkOrderStatus.PendingApproval
        && !context.RequestCategories.Any(category => category.Id == row.CategoryId && category.IsSensitive));

    /// <summary>
    /// The jobs that this person of a vendor works on now. Everything that can close a job stands here and nowhere else:
    /// the job itself, the access and its end, the membership, the vendor, the contract and the work.
    /// </summary>
    public static IQueryable<VendorJob> PortalJobs(
        this ProteoDbContext context, Guid userId, Guid vendorId, DateTimeOffset now, DateOnly today)
    {
        var contracts = context.ContractsOn(today);
        var work = context.WorkForVendors();
        return context.VendorJobs.Where(row => row.VendorId == vendorId && row.ClosedAt == null
            && context.VendorAccessJobs.Any(link => link.JobId == row.Id
                && context.VendorAccesses.Any(access => access.Id == link.AccessId
                    && access.EndedAt == null && access.ValidUntil > now
                    && context.Memberships.Any(member =>
                        member.Id == access.MembershipId && member.UserId == userId && member.IsActive)))
            && context.Vendors.Any(vendor => vendor.Id == vendorId && vendor.IsActive)
            && contracts.Any(contract => contract.Id == row.ContractId)
            && work.Any(order => order.Id == row.WorkOrderId));
    }
}

internal static class VendorRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>The vendor, the contract, the job or the access has ended or stands at another step.</summary>
    public static RejectedException WrongStatus() => new(RejectionKind.Conflict, "vendor_job.wrong_status");

    public static void RequireVersion(int present, int known)
    {
        if (present != known)
        {
            throw Outdated();
        }
    }

    public static RejectedException Outdated() => new(RejectionKind.Conflict, "version.conflict");
}
