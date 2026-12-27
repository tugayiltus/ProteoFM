using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Vendors;

/// <summary>
/// Lets one person of a vendor into the vendor portal until a time, for the jobs that are named and for no other
/// (ADR-0063). Purchase orders need their own permission in it.
/// </summary>
public sealed class VendorAccess : ITenantOwned
{
    public const string Subject = "vendor_access";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid InvitationId { get; init; }

    /// <summary>The membership of the person since the invitation was accepted.</summary>
    public Guid? MembershipId { get; set; }

    public required DateTimeOffset ValidUntil { get; set; }

    /// <summary>Whether the person also sees and answers the purchase orders that were sent to the vendor (ADR-0067).</summary>
    public bool OpensOrders { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>A job that the person may see and answer.</summary>
public sealed class VendorAccessJob : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid AccessId { get; init; }

    public required Guid JobId { get; init; }
}
