using System.Text.Json.Serialization;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Findings;

/// <summary>A finding that a person writes down. Exactly one of the work, the asset and the place is given.</summary>
/// <param name="LocationId">A facility is a place too.</param>
public sealed record NewFinding(
    string Title, string? Description, [property: JsonRequired] FindingSeverity Severity, Guid? WorkOrderId = null, Guid? AssetId = null,
    Guid? LocationId = null);

/// <param name="Version">The version that the person saw.</param>
/// <param name="ResponsibleId">The membership of somebody who sees work in the facility.</param>
public sealed record FindingAssignment(
    [property: JsonRequired] int Version, [property: JsonRequired] FindingSeverity Severity,
    [property: JsonRequired] Guid ResponsibleId, [property: JsonRequired] DateTimeOffset DueAt);

/// <param name="Version">The version that the person saw.</param>
public sealed record NewCorrection(
    [property: JsonRequired] int Version, string RootCause, string Correction, string? Prevention);

/// <summary>The lists of findings that somebody works through.</summary>
public enum FindingListState
{
    /// <summary>A correction is owed, also when it is late.</summary>
    Open,

    /// <summary>A correction is owed, and the due time has passed.</summary>
    Overdue,
    AwaitingVerification,
    Closed,

    /// <summary>Closed, and the last correction was handed over by the due time.</summary>
    ClosedInTime,
}

/// <param name="Mine">Only those that name the person as responsible.</param>
/// <param name="ProcedureId">Only those from inspections that ask this procedure, in any version.</param>
/// <param name="ProgramId">Only those from inspections of the rounds of this program.</param>
public sealed record FindingFilter(
    bool Mine = false, Guid? FacilityId = null, Guid? InspectionId = null, Guid? WorkOrderId = null,
    FindingSeverity? Severity = null, FindingListState? State = null, Guid? ProcedureId = null,
    Guid? ProgramId = null);

/// <summary>Work of a finding. Whoever may not open it sees its number, its state and its team, and no more.</summary>
/// <param name="Details">Null when the person may not open the work.</param>
public sealed record FindingWork(string Number, WorkOrderStatus Status, string? TeamName, FindingWorkDetails? Details);

public sealed record FindingWorkDetails(Guid WorkOrderId, string Title);

/// <param name="IsOverdue">The due time has passed and the correction is still owed.</param>
/// <param name="Path">The names from the facility down to the place.</param>
/// <param name="Work">The work during which it was found.</param>
/// <param name="CorrectiveWork">The one work that corrects it.</param>
/// <param name="ResponsibleName">Null when nobody is responsible, or the person is not a member any more.</param>
/// <param name="TimeZone">The one of the facility.</param>
/// <param name="CorrectedAt">When the last correction was handed over.</param>
public sealed record FindingItem(
    Guid Id, FindingState State, FindingSeverity Severity, bool IsCriticalQuestion, bool IsOverdue, string Title,
    Guid FacilityId, IReadOnlyList<string> Path, AssetReference? Asset, Guid? InspectionId, FindingWork? Work,
    FindingWork? CorrectiveWork, Guid? ResponsibleId, string? ResponsibleName, DateTimeOffset? DueAt,
    string TimeZone, DateTimeOffset CreatedAt, DateTimeOffset? CorrectedAt, DateTimeOffset? ClosedAt, int Version);

/// <param name="CorrectedByName">Null when the person is not a member any more.</param>
public sealed record FindingCorrectionItem(
    Guid Id, string RootCause, string Correction, string? Prevention, string? CorrectedByName, DateTimeOffset CorrectedAt);

/// <param name="CorrectionId">The correction that was looked at.</param>
/// <param name="DecidedByName">Null when the person is not a member any more.</param>
public sealed record FindingVerificationItem(
    Guid Id, Guid CorrectionId, VerificationOutcome Outcome, string Reason, string? DecidedByName,
    DateTimeOffset DecidedAt);

/// <param name="Verifications">Every decision about a correction, the latest first.</param>
/// <param name="CanVerify">The person had no part in the correction, and it waits for a decision.</param>
/// <param name="Corrections">Every hand-over, the latest first.</param>
/// <param name="IsFollowedElsewhere">
/// Open work follows already from an earlier report of this place in the same cleaning, so this finding gets none of its own.
/// People correct and verify it by hand.
/// </param>
/// <param name="CanSeeInspection">The finding comes from an inspection that the person may open, with its records.</param>
/// <param name="Measurement">Null when the finding does not come from a measurement.</param>
/// <param name="SerialNumber">The piece that the person of the inspection named.</param>
/// <param name="NeedsService">That person said that a company from outside is needed. Nothing is ordered by it.</param>
public sealed record FindingDetails(
    Guid Id, int Version, FindingItem Item, string? Description, string? CreatedByName,
    IReadOnlyList<FindingCorrectionItem> Corrections, IReadOnlyList<FindingVerificationItem> Verifications,
    bool CanSeeInspection, bool CanAssign, bool CanCreateOrder, bool CanCorrect, bool CanVerify, bool CanReopen,
    bool IsFollowedElsewhere, FindingMeasurement? Measurement, string? SerialNumber, bool NeedsService);

/// <summary>The measurement outside the limits that the finding comes from. Values are never converted.</summary>
/// <param name="Least">A lower value is outside. Null without this limit.</param>
/// <param name="Most">A higher value is outside. Null without this limit.</param>
/// <param name="Value">The first value outside the limits.</param>
/// <param name="Latest">Null when nobody measured again.</param>
public sealed record FindingMeasurement(
    MeasuredQuantity Quantity, MeasuredUnit Unit, decimal? Least, decimal? Most, decimal Value,
    DateTimeOffset MeasuredAt, LaterMeasurement? Latest);

/// <summary>The last value for the same condition. It changes nothing in the state of the finding.</summary>
public sealed record LaterMeasurement(decimal Value, DateTimeOffset MeasuredAt, bool IsOutside);

/// <summary>One event in the life of a finding. A name is null when the person is not a member any more.</summary>
/// <param name="ToName">Who became responsible.</param>
public sealed record FindingHistoryItem(
    Guid Id, string Action, string? ActorName, DateTimeOffset OccurredAt, string? FromName, string? ToName);
