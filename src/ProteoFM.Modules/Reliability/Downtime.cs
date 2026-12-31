using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Reliability;

/// <summary>A way in which things break, such as a leak. Each organization keeps its own list.</summary>
public sealed class FailureMode : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>A time in which an asset stood still. People record one, and so does an alarm of a machine
/// whose code a planner marked as a downtime (ADR-0083). Work never does.</summary>
public sealed class Downtime : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "downtime";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required bool IsPlanned { get; set; }

    public required DateTimeOffset StartedAt { get; set; }

    /// <summary>Null while it is going on.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Only for a downtime that nobody planned.</summary>
    public Guid? FailureModeId { get; set; }

    public required string Reason { get; set; }

    public string? Effect { get; set; }

    public string? RootCause { get; set; }

    /// <summary>The work that belongs to it. Its state says nothing about the downtime.</summary>
    public Guid? WorkOrderId { get; set; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>Who ended it, or null when it was recorded with its end.</summary>
    public Guid? EndedBy { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>The values of a downtime before somebody corrected it. It is only added, never changed.</summary>
public sealed class DowntimeCorrection : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid DowntimeId { get; init; }

    public required bool IsPlanned { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? EndedAt { get; init; }

    public Guid? FailureModeId { get; init; }

    public required string Reason { get; init; }

    public string? Effect { get; init; }

    public string? RootCause { get; init; }

    public Guid? WorkOrderId { get; init; }

    /// <summary>Why the values were wrong.</summary>
    public required string CorrectionReason { get; init; }

    public required Guid CorrectedBy { get; init; }

    public required DateTimeOffset CorrectedAt { get; init; }
}
