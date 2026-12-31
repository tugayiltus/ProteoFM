using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Reliability;

/// <summary>
/// What an asset produced in a time. Each amount can be unknown, and then it stays unknown: nothing is estimated. A wrong
/// record is withdrawn with a reason and entered again.
/// </summary>
public sealed class ProductionRecord : ITenantOwned
{
    public const string Subject = "production_record";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset EndedAt { get; init; }

    /// <summary>The minutes in which the asset should have run.</summary>
    public int? PlannedMinutes { get; init; }

    /// <summary>All pieces, good and bad.</summary>
    public decimal? Produced { get; init; }

    public decimal? Good { get; init; }

    /// <summary>The amount that the asset makes in an hour at full speed.</summary>
    public decimal? IdealPerHour { get; init; }

    public required string Unit { get; init; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }

    public DateTimeOffset? WithdrawnAt { get; set; }

    public Guid? WithdrawnBy { get; set; }

    public string? WithdrawalReason { get; set; }

    public int Version { get; set; } = 1;
}
