using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Purchasing;

public enum PurchaseQueueKind
{
    General,
    Maintenance,
    Production,
}

/// <summary>
/// Where the purchase requests of some categories at one site wait. Only its members and whoever approves orders there see
/// what is in it (ADR-0067).
/// </summary>
public sealed class PurchaseQueueRecord : ITenantOwned
{
    public const string Subject = "purchase_queue";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required PurchaseQueueKind Kind { get; set; }

    public required string Name { get; set; }

    /// <summary>A closed queue takes no new requests. What is in it stays there.</summary>
    public bool IsActive { get; set; } = true;

    public int Version { get; set; } = 1;
}

/// <summary>A category of requests whose purchases go to the queue. A category has one queue at a site.</summary>
public sealed class PurchaseQueueCategory : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid QueueId { get; init; }

    public required Guid CategoryId { get; init; }
}

/// <summary>A person who buys what is in the queue.</summary>
public sealed class PurchaseQueueMember : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid QueueId { get; init; }

    public required Guid MembershipId { get; init; }
}
