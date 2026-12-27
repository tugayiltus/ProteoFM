using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Costs;

public enum CostKind
{
    /// <summary>Counted time at the rate of its day.</summary>
    Labour,

    /// <summary>An issued part at the price of its movement. A return is a line of its own below zero.</summary>
    Part,

    /// <summary>What another company did.</summary>
    OutsideService,
    Other,
}

/// <summary>
/// One line of cost with exactly one source: a time entry, a movement of the stock, or the person who wrote it. A line is never
/// changed. A wrong one is taken back by a second line with the opposite amount. Site, asset and department are those of the
/// moment, so an asset that moves leaves its cost at the old site (ADR-0068).
/// </summary>
public sealed class CostEntry : ITenantOwned
{
    public const string Subject = "cost_entry";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public Guid? AssetId { get; init; }

    public Guid? WorkOrderId { get; init; }

    public Guid? DepartmentId { get; init; }

    public required CostKind Kind { get; init; }

    /// <summary>The day in the time zone of the site.</summary>
    public required DateOnly CostOn { get; init; }

    public required decimal Amount { get; init; }

    public required string Currency { get; init; }

    public int? Minutes { get; init; }

    public decimal? Quantity { get; init; }

    public decimal? UnitPrice { get; init; }

    public Guid? TimeEntryId { get; init; }

    public Guid? RateId { get; init; }

    public Guid? PartId { get; init; }

    public Guid? MovementId { get; init; }

    public Guid? VendorId { get; init; }

    public Guid? VendorJobId { get; init; }

    public Guid? ReversesId { get; init; }

    public string? Description { get; init; }

    /// <summary>Only a line that a person wrote has one.</summary>
    public Guid? EnteredBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
