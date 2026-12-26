using System.Text.Json.Serialization;
using ProteoFM.Modules.Inspections;

namespace ProteoFM.Modules.Cleaning;

/// <summary>What a round of cleaning is at this moment. Nothing of it is stored.</summary>
public enum CleaningRoundState
{
    /// <summary>Nobody has begun it, and its window is open.</summary>
    Waiting,
    InProgress,

    /// <summary>Somebody has begun it, and its window is over. It can still be finished.</summary>
    Late,

    /// <summary>Nobody began it in its window.</summary>
    Missed,

    /// <summary>It is over, and a place was left out. It stays so, also when another round makes up for the place.</summary>
    Incomplete,

    /// <summary>Every place was cleaned, and the supervisor has not looked at it yet.</summary>
    AwaitingCheck,
    Accepted,

    /// <summary>The supervisor had places cleaned again.</summary>
    SentBack,
}

/// <param name="Rounds">What the lists of all rounds can be asked.</param>
/// <param name="ZoneId">Only those of one zone.</param>
public sealed record CleaningRoundFilter(InspectionRoundFilter Rounds, Guid? ZoneId = null);

/// <param name="Round">What every round shows.</param>
/// <param name="ZoneName">The present name of the zone.</param>
/// <param name="Shift">What the program called the time when the round was made.</param>
/// <param name="Confirmed">At how many places somebody read the label.</param>
/// <param name="Cleaned">At how many places the work is handed in.</param>
/// <param name="IsComplete">Whether every place was confirmed and cleaned. A place that was left out keeps it from that.</param>
/// <param name="Repeats">Why the round cleans places of an earlier one. Empty for an ordinary round.</param>
/// <param name="RepeatsRoundId">The earlier round.</param>
public sealed record CleaningRoundItem(
    Guid Id, InspectionRoundItem Round, CleaningRoundState State, Guid ZoneId, string ZoneName, string Shift,
    IReadOnlyList<string> Products, IReadOnlyList<string> Equipment, int Confirmed, int Cleaned, bool IsComplete,
    CleaningRepeat? Repeats, Guid? RepeatsRoundId);

/// <param name="Stop">What every checkpoint shows. Its inspection has the photos before and after the work.</param>
/// <param name="ConfirmedByName">Null when nobody was there yet, or when the person is not a member any more.</param>
/// <param name="FollowUpWorkOrderId">The one work that follows from what was wrong there.</param>
public sealed record CleaningCheckpointItem(
    RoundCheckpointItem Stop, DateTimeOffset? ConfirmedAt, string? ConfirmedByName, Guid? FollowUpWorkOrderId);

/// <param name="CheckedByName">Null when the person is not a member any more.</param>
public sealed record CleaningCheckItem(
    CleaningVerdict Verdict, string? Reason, string? CheckedByName, DateTimeOffset CheckedAt);

/// <param name="NextCheckpointId">The first place that is not settled. Empty when the round is over.</param>
/// <param name="Check">What the supervisor said.</param>
/// <param name="MakeUpRoundId">The round that makes up for the places that were left out, or for the whole round when nobody began it in time.</param>
/// <param name="AgainRoundId">The round that cleans places again after the check.</param>
/// <param name="CanCheck">Whether the reader plans work there, did not clean in the round, and nobody has checked it.</param>
public sealed record CleaningRoundDetails(
    Guid Id, CleaningRoundItem Item, Guid? NextCheckpointId, IReadOnlyList<CleaningCheckpointItem> Checkpoints,
    string? CreatedByName, DateTimeOffset CreatedAt, CleaningCheckItem? Check, Guid? MakeUpRoundId, Guid? AgainRoundId,
    bool CanCheck);

/// <param name="Code">What the camera read or the person typed: the code of the label, or its address.</param>
public sealed record CleaningArrival(string Code);

/// <param name="Reason">Why nobody cleans the place this time.</param>
public sealed record CleaningOmission(string Reason);

/// <param name="Reason">Needed when places are cleaned again.</param>
/// <param name="CheckpointIds">The places to clean again. Empty when the round is accepted.</param>
public sealed record CleaningDecision(
    [property: JsonRequired] CleaningVerdict Verdict, string? Reason, IReadOnlyList<Guid> CheckpointIds);
