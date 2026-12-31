using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Reliability;

/// <summary>
/// One way an asset can fail, or every asset of a category: its effect, cause and control, each rated by a person from 1
/// to 10. The numbers order the work. They are no probability (ADR-0084).
/// </summary>
public sealed class FailureAnalysis : ITenantOwned
{
    public const string Subject = "failure_analysis";
    public const int LowestRating = 1;
    public const int HighestRating = 10;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Either the asset or the category is set, never both.</summary>
    public Guid? AssetId { get; init; }

    public Guid? CategoryId { get; init; }

    public required Guid FailureModeId { get; init; }

    public string Effect { get; set; } = string.Empty;

    public string Cause { get; set; } = string.Empty;

    /// <summary>What is done against it today. Null when nothing is done.</summary>
    public string? Control { get; set; }

    /// <summary>How bad the effect is. 10 is the worst.</summary>
    public int Severity { get; set; }

    /// <summary>How often a person expects the cause. 10 is the most often.</summary>
    public int Occurrence { get; set; }

    /// <summary>How hard it is to find in time. 10 is the hardest.</summary>
    public int Detection { get; set; }

    public bool IsActive { get; set; } = true;

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>The values of an analysis before a change, and why they were changed.</summary>
public sealed class FailureAnalysisChange : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AnalysisId { get; init; }

    public required string Effect { get; init; }

    public required string Cause { get; init; }

    public string? Control { get; init; }

    public required int Severity { get; init; }

    public required int Occurrence { get; init; }

    public required int Detection { get; init; }

    public required bool IsActive { get; init; }

    public required string Reason { get; init; }

    public required Guid ChangedBy { get; init; }

    public required DateTimeOffset ChangedAt { get; init; }
}
