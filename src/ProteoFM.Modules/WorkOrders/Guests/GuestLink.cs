using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders.Guests;

/// <summary>
/// Opens one place for people without an account. They can ask there for the chosen services and for nothing else. Without
/// such a link nothing is open.
/// </summary>
public sealed class GuestLink : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The place in the facility. Empty for the facility itself.</summary>
    public Guid? LocationId { get; init; }

    /// <summary>The services that were chosen. Whether one is really offered is decided again at every use.</summary>
    public required List<Guid> DefinitionIds { get; init; }

    /// <summary>The code itself is shown once, when the link is created.</summary>
    public required byte[] CodeHash { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Empty for a printed label, which works until somebody revokes it.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>Marks a request as one of a guest, and finds it by the key that only the guest holds.</summary>
public sealed class GuestRequest : ITenantOwned
{
    /// <summary>Stands for the guest where a person with an account has the id of the account.</summary>
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid GuestLinkId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required byte[] KeyHash { get; init; }

    /// <summary>Tells a repeat from a different request with the same key.</summary>
    public required byte[] ContentHash { get; init; }

    /// <summary>The words of the guest. The planners can change those of the work, and the guest does not read that.</summary>
    public required string Title { get; init; }

    public required string Description { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
