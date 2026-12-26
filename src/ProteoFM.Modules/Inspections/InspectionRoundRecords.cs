using System.Text.Json.Serialization;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>What a round is at this moment. Nothing of it is stored.</summary>
public enum InspectionRoundState
{
    /// <summary>Nobody has begun it, and its window is open.</summary>
    Waiting,

    /// <summary>Somebody has begun it. As a filter this includes the late ones.</summary>
    InProgress,

    /// <summary>Somebody has begun it, and its window is over. It can still be finished.</summary>
    Late,
    Finished,

    /// <summary>Nobody began it in its window. It cannot be begun any more.</summary>
    Missed,
}

/// <param name="Mine">Only those with a checkpoint of the reader.</param>
/// <param name="State">Empty: all.</param>
/// <param name="FacilityId">Only those of one facility.</param>
/// <param name="ProgramId">Only those of one program.</param>
public sealed record InspectionRoundFilter(
    bool Mine = false, InspectionRoundState? State = null, Guid? FacilityId = null, Guid? ProgramId = null);

/// <param name="ProgramName">The present name of the program.</param>
/// <param name="TimeZone">The one of the facility.</param>
/// <param name="PeriodOn">The day of the period. Empty when a person started the round.</param>
/// <param name="DueAt">The end of the window.</param>
/// <param name="Checkpoints">How many there are.</param>
/// <param name="Settled">How many are handed in, not applicable or left out.</param>
/// <param name="Score">In percent. Empty until the end, and when no checkpoint counts.</param>
/// <param name="IsNonconforming">Whether a critical item failed in one of the inspections. Empty until the end.</param>
public sealed record InspectionRoundItem(
    Guid Id, Guid ProgramId, string ProgramName, Guid FacilityId, string FacilityName, string? TeamName, string TimeZone,
    InspectionRoundState State, DateOnly? PeriodOn, DateTimeOffset StartsAt, DateTimeOffset DueAt,
    DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, int Checkpoints, int Settled, decimal? Score,
    bool? IsNonconforming);

/// <summary>One stop of a round.</summary>
/// <param name="Path">The names from the facility down to the place.</param>
/// <param name="Procedure">The version that was the newest when the round was made.</param>
/// <param name="AssigneeName">Null when the person is not a member any more.</param>
/// <param name="InspectionId">Its inspection that was not cancelled.</param>
/// <param name="Outcome">Why it has no inspection.</param>
/// <param name="OutcomeByName">Null when the person is not a member any more.</param>
/// <param name="CanOpen">It is the next one, and the reader is responsible for it.</param>
/// <param name="CanSettle">It is the next one, and the reader can leave it out.</param>
public sealed record RoundCheckpointItem(
    Guid Id, int Position, IReadOnlyList<string> Path, AssetReference? Asset, string? Hint, BoundProcedure Procedure,
    string? AssigneeName, Guid? InspectionId, InspectionStatus? InspectionStatus, decimal? Score, bool? IsNonconforming,
    CheckpointOutcome? Outcome, string? OutcomeReason, string? OutcomeByName, DateTimeOffset? OutcomeAt,
    bool CanOpen, bool CanSettle);

/// <param name="NextCheckpointId">The first one that is not settled. Empty when the round is finished or missed.</param>
/// <param name="Checkpoints">In their order.</param>
public sealed record InspectionRoundDetails(
    Guid Id, InspectionRoundItem Item, Guid? NextCheckpointId, IReadOnlyList<RoundCheckpointItem> Checkpoints,
    string? CreatedByName, DateTimeOffset CreatedAt);

/// <param name="Outcome">Not applicable, or left out.</param>
/// <param name="Reason">Why nobody inspects it this time.</param>
public sealed record CheckpointSettlement([property: JsonRequired] CheckpointOutcome Outcome, string Reason);
