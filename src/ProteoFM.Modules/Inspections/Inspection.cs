using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Inspections;

public enum InspectionStatus
{
    Open,

    /// <summary>The server found it complete. Nothing in it changes any more.</summary>
    HandedIn,
    Cancelled,
}

/// <summary>A published procedure that a person fills, for a work order or on its own.</summary>
public sealed class Inspection : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "inspection";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The questions. The database gives nobody the right to change it.</summary>
    public required Guid ProcedureVersionId { get; init; }

    /// <summary>
    /// The work that it belongs to. The place, the asset, the person and the due time are then those of the work. The hand-in
    /// keeps the place and the asset of that moment here.
    /// </summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>The stop of a round that opened it. It then stands alone, with the place and the person of the stop.</summary>
    public Guid? RoundCheckpointId { get; init; }

    /// <summary>The last control of finished work that it fills. It then stands alone, with the place of the work.</summary>
    public Guid? LastControlId { get; init; }

    /// <summary>The period of an environment obligation that it records. It then stands alone, without a place.</summary>
    public Guid? EnvironmentPeriodId { get; init; }

    public Guid? LocationId { get; set; }

    public Guid? AssetId { get; set; }

    /// <summary>The membership of the person who fills it. Empty for work.</summary>
    public Guid? AssigneeId { get; init; }

    public DateTimeOffset? DueAt { get; init; }

    public InspectionStatus Status { get; set; }

    /// <summary>The time in, by the clock of the server.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>The time out, by the clock of the server.</summary>
    public DateTimeOffset? HandedInAt { get; set; }

    public Guid? HandedInBy { get; set; }

    /// <summary>In percent, as <see cref="InspectionResult"/> gave it at the hand-in. Empty when no item counts.</summary>
    public decimal? Score { get; set; }

    /// <summary>Whether a critical item failed. Empty until the hand-in.</summary>
    public bool? IsNonconforming { get; set; }

    /// <summary>The names of the hand-in, so that a later print says the same. Empty before.</summary>
    public InspectionHeading? Heading { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public string? CancelReason { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Goes up with every change of the answers and their evidence. A signature names the state that it covers.</summary>
    public int AnswersVersion { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>The names around an inspection that somebody can change later. It holds no name of a person.</summary>
/// <param name="Place">The names from the facility down.</param>
/// <param name="Asset">Its code and name.</param>
/// <param name="Work">The number and the title of the work.</param>
public sealed record InspectionHeading(
    string Organization, string TimeZone, IReadOnlyList<string> Place, string? Asset, string? Work);
