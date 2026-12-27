using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Cleaning;

/// <summary>
/// What a program of rounds says beyond its order, its frequency and its people when the rounds clean. The program itself is
/// the one of the inspections (ADR-0053).
/// </summary>
public sealed class CleaningProgram : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ProgramId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The location that is cleaned. Each checkpoint is this place or one below it.</summary>
    public required Guid ZoneId { get; set; }

    /// <summary>What the people call the time of the round, for example "Early". It is not a shift of a person.</summary>
    public required string Shift { get; set; }

    public required List<string> Products { get; set; }

    public required List<string> Equipment { get; set; }
}

/// <summary>Why a round cleans places of an earlier one once more.</summary>
public enum CleaningRepeat
{
    /// <summary>The earlier round left them out.</summary>
    MakeUp,

    /// <summary>The supervisor was not content with them.</summary>
    CleanAgain,

    /// <summary>Nobody began the earlier round in time. The system made this one, for all its places.</summary>
    NotStarted,
}

/// <summary>What makes a round one of cleaning. It keeps what the program said when the round was made.</summary>
public sealed class CleaningRound : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid RoundId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ZoneId { get; init; }

    public required string Shift { get; init; }

    public required List<string> Products { get; init; }

    public required List<string> Equipment { get; init; }

    public CleaningRepeat? Repeats { get; init; }

    public Guid? RepeatsRoundId { get; init; }

    /// <summary>When people are told that the round is late. Null once they were told, and when the round is finished.</summary>
    public DateTimeOffset? NoticeAt { get; set; }
}

/// <summary>Somebody read the label at the place of a checkpoint.</summary>
public sealed class CleaningConfirmation : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid CheckpointId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ConfirmedBy { get; init; }

    public required DateTimeOffset ConfirmedAt { get; init; }
}

public enum CleaningVerdict
{
    Accepted,
    CleanAgain,
}

/// <summary>What the supervisor said about a finished round.</summary>
public sealed class CleaningCheck : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid RoundId { get; init; }

    public required Guid FacilityId { get; init; }

    public required CleaningVerdict Verdict { get; init; }

    /// <summary>Needed when the places are cleaned again.</summary>
    public required string? Reason { get; init; }

    public required Guid CheckedBy { get; init; }

    public required DateTimeOffset CheckedAt { get; init; }
}

/// <summary>
/// The one work that follows from what was wrong at a place of a program. It stays the only one until a report finds that work
/// ended. The database keeps a second open one out.
/// </summary>
public sealed class CleaningFollowUp : ITenantOwned
{
    public const string Subject = "cleaning_follow_up";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ProgramId { get; init; }

    public required Guid LocationId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>How often the place was reported while this work was open.</summary>
    public required int Reports { get; set; }

    public required DateTimeOffset OpenedAt { get; init; }

    public required DateTimeOffset ReportedAt { get; set; }

    /// <summary>When a report found the work ended and a new follow-up took its place.</summary>
    public DateTimeOffset? ClosedAt { get; set; }
}
