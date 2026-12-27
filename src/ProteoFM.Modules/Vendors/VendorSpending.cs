namespace ProteoFM.Modules.Vendors;

/// <param name="Currency">The three letters of the currency. Amounts of different currencies are never added.</param>
public sealed record VendorAmount(string Currency, decimal Amount);

/// <summary>
/// The value that a vendor delivered to an organization this year. Every amount belongs to a site, and only the sites
/// named here count.
/// </summary>
public interface IVendorSpending
{
    /// <param name="vendorId">The vendor.</param>
    /// <param name="facilityIds">The sites whose costs the person may see. Null means all of them.</param>
    /// <param name="from">The first day of the year at the organization.</param>
    /// <param name="cancellationToken">Ends the work early.</param>
    Task<IReadOnlyList<VendorAmount>> SinceAsync(
        Guid vendorId, IReadOnlyCollection<Guid>? facilityIds, DateOnly from, CancellationToken cancellationToken);
}
