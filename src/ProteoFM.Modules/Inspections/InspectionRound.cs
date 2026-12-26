using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Inspections;

/// <summary>What a program produced for one period, or what a person started by hand. It keeps its own checkpoints.</summary>
public sealed class InspectionRound : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "inspection_round";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ProgramId { get; init; }

    public required Guid FacilityId { get; init; }

    public Guid? TeamId { get; init; }

    /// <summary>The day of the period. Empty when a person started the round.</summary>
    public DateOnly? PeriodOn { get; init; }

    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The end of the window. Until then it can be begun.</summary>
    public required DateTimeOffset DueAt { get; init; }

    /// <summary>When the first checkpoint was opened or settled.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>When the last checkpoint was settled.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>In percent. Empty until the end, and when no checkpoint counts.</summary>
    public decimal? Score { get; set; }

    /// <summary>Whether a critical item failed in one of its inspections. Empty until the end.</summary>
    public bool? IsNonconforming { get; set; }

    /// <summary>The person who started it by hand.</summary>
    public Guid? CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Nobody began it in its window.</summary>
    internal bool IsMissed(DateTimeOffset now) => StartedAt is null && DueAt <= now;
}

/// <summary>Why a checkpoint has no inspection.</summary>
public enum CheckpointOutcome
{
    /// <summary>It leaves the divisor of the score.</summary>
    NotApplicable,

    /// <summary>It stays in the divisor with no points.</summary>
    LeftOut,
}

/// <summary>One stop of a round, as the program had it when the round was made.</summary>
public sealed class InspectionRoundCheckpoint : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid RoundId { get; init; }

    public required int Position { get; init; }

    /// <summary>Same as the one of the round, so that the database can check the place.</summary>
    public required Guid FacilityId { get; init; }

    public Guid? LocationId { get; init; }

    public Guid? AssetId { get; init; }

    /// <summary>The newest version when the round was made.</summary>
    public required Guid ProcedureVersionId { get; init; }

    public required Guid AssigneeId { get; init; }

    public string? Hint { get; init; }

    public CheckpointOutcome? Outcome { get; set; }

    public string? OutcomeReason { get; set; }

    public Guid? OutcomeBy { get; set; }

    public DateTimeOffset? OutcomeAt { get; set; }
}
