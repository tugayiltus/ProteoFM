using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Parts;

public enum ProposalState
{
    /// <summary>A draft. Nothing was ordered, and nothing is sent.</summary>
    Open,

    /// <summary>A person wants to order it. The order itself does not exist yet.</summary>
    Accepted,
    Dismissed,
}

/// <summary>What the worker suggests to order for one warehouse, with the numbers that it saw.</summary>
public sealed class StockProposal : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "stock_proposal";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PartId { get; init; }

    public required Guid WarehouseId { get; init; }

    public required Guid FacilityId { get; init; }

    public ProposalState State { get; set; }

    /// <summary>What fills the warehouse up to the target.</summary>
    public required decimal Quantity { get; init; }

    public required decimal OnHand { get; init; }

    public required decimal Reserved { get; init; }

    public required decimal OpenOrders { get; init; }

    public required decimal Target { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>Required when it is dismissed.</summary>
    public string? Reason { get; set; }

    public int Version { get; set; } = 1;
}
