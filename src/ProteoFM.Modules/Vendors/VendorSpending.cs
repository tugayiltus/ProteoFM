namespace ProteoFM.Modules.Vendors;

/// <param name="Currency">The three letters of the currency. Amounts of different currencies are never added.</param>
public sealed record VendorAmount(string Currency, decimal Amount);

/// <summary>
/// What an organization paid to a vendor this year. This is where prices and expenses join the vendors. Every amount
/// belongs to a site, and only the sites named here count.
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

/// <summary>There are no prices and no expenses yet, so there is no amount either.</summary>
public sealed class NoVendorSpending : IVendorSpending
{
    public Task<IReadOnlyList<VendorAmount>> SinceAsync(
        Guid vendorId, IReadOnlyCollection<Guid>? facilityIds, DateOnly from, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<VendorAmount>>([]);
}
