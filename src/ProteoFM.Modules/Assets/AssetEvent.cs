using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assets;

public enum AssetEventKind
{
    Purchase,
    Installation,
    StartOfUse,
    Contract,
    Warranty,
    Insurance,
    Renewal,
    Transfer,
    Retirement,
    BackInUse,
}

/// <summary>
/// One step in the life of an asset. The asset itself says how things are now; these rows say how they came to be, and are only
/// added to (ADR-0068).
/// </summary>
public sealed class AssetEvent : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    /// <summary>The site of the asset at that time.</summary>
    public required Guid FacilityId { get; init; }

    public required AssetEventKind Kind { get; init; }

    public required DateOnly OccurredOn { get; init; }

    /// <summary>The last day of a contract, a warranty or an insurance.</summary>
    public DateOnly? EndsOn { get; init; }

    /// <summary>A price for the history. It is no line of cost, so it never counts twice.</summary>
    public decimal? Amount { get; init; }

    public string? Currency { get; init; }

    public Guid? VendorId { get; init; }

    public string? Reference { get; init; }

    public string? Note { get; init; }

    public Guid? TransferId { get; init; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }
}
