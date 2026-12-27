using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>Where a period stands. Only a recorded value inside approved limits is <see cref="Within"/>.</summary>
public enum EnvironmentPeriodState
{
    /// <summary>There is still time for the record.</summary>
    Waiting,

    /// <summary>The time is over and there is no record.</summary>
    Missing,

    Within,
    Outside,

    /// <summary>There is a value, but there were no approved limits when it was recorded.</summary>
    Unjudged,
}

/// <param name="ResponsibleId">The membership of a technician of the site. Exactly one of this and the team.</param>
/// <param name="FieldId">A number of the newest published version of the procedure.</param>
/// <param name="GraceDays">The days after a period in which its record is still in time.</param>
public sealed record NewEnvironmentObligation(
    Guid FacilityId, EnvironmentMedium Medium, string Name, string Source, Guid? ResponsibleId, Guid? TeamId,
    Guid ProcedureId, Guid FieldId, RecurrenceUnit PeriodUnit, int PeriodEvery, DateOnly StartsOn, int GraceDays,
    DateOnly? EndsOn);

/// <param name="Version">The obligation as the person has seen it.</param>
public sealed record EnvironmentObligationChange(
    int Version, string Name, string Source, Guid? ResponsibleId, Guid? TeamId, DateOnly? EndsOn);

/// <param name="Least">The lowest value within the limit. At least one of the two is set.</param>
/// <param name="Most">The highest value within the limit.</param>
/// <param name="Basis">Why the organization sets these limits.</param>
public sealed record NewEnvironmentThreshold(decimal? Least, decimal? Most, string Basis);

public sealed record EnvironmentThresholdRefusal(string Reason);

/// <param name="ValidUntil">The last day. Empty: it does not end.</param>
/// <param name="RenewsId">The document that this one takes the place of.</param>
public sealed record NewEnvironmentDocument(string Name, string? DocumentNumber, DateOnly? ValidUntil, Guid? RenewsId);

public sealed record EnvironmentObligationFilter(
    Guid? FacilityId = null, EnvironmentMedium? Medium = null, bool? HasMissing = null);

public sealed record EnvironmentTeam(Guid Id, string Name);

/// <summary>How many periods stand where. A period without a record in time counts as missing and never as within.</summary>
/// <param name="Total">All periods that have begun.</param>
public sealed record EnvironmentCounts(int Total, int Waiting, int Missing, int Within, int Outside, int Unjudged);

/// <param name="Version">The number that a change sends back.</param>
/// <param name="FieldLabel">The name of the number in the newest form, or nothing when the form lost it.</param>
public sealed record EnvironmentObligationItem(
    Guid Id, int Version, Guid FacilityId, string FacilityName, EnvironmentMedium Medium, string Name, string Source,
    PersonItem? Responsible, EnvironmentTeam? Team, Guid ProcedureId, string ProcedureTitle, Guid FieldId,
    string? FieldLabel, string Unit, RecurrenceUnit PeriodUnit, int PeriodEvery, DateOnly StartsOn, int GraceDays,
    DateOnly? EndsOn, EnvironmentCounts Counts);

/// <param name="IsCurrent">True for the approved version that judges the records from now on.</param>
/// <param name="CanDecide">True when this person may approve or refuse it.</param>
public sealed record EnvironmentThresholdItem(
    Guid Id, int Number, decimal? Least, decimal? Most, string Basis, EnvironmentThresholdState State, bool IsCurrent,
    string? WrittenBy, DateTimeOffset WrittenAt, string? DecidedBy, DateTimeOffset? DecidedAt, string? RefusalReason,
    bool CanDecide);

public sealed record EnvironmentFile(Guid Id, string Name, string ContentType, FileScanState ScanState);

/// <param name="HasEnded">True when the last day has passed at the site.</param>
/// <param name="RenewedById">The document that took its place.</param>
public sealed record EnvironmentDocumentItem(
    Guid Id, string Name, string? DocumentNumber, DateOnly? ValidUntil, bool HasEnded, Guid? RenewsId, Guid? RenewedById,
    EnvironmentFile? File, string? CreatedBy, DateTimeOffset CreatedAt);

/// <param name="FindingId">Empty when this person may not see the case.</param>
public sealed record EnvironmentBreachItem(
    Guid Id, EnvironmentBreachKind Kind, DateOnly? PeriodFirstDay, Guid? DocumentId, DateTimeOffset CreatedAt,
    FindingState State, Guid? FindingId);

public sealed record EnvironmentObligationDetails(
    EnvironmentObligationItem Item, IReadOnlyList<EnvironmentThresholdItem> Thresholds,
    IReadOnlyList<EnvironmentDocumentItem> Documents, IReadOnlyList<EnvironmentBreachItem> Breaches, bool CanChange,
    bool CanRecord);

/// <param name="IsLate">True when the record came after the due time, also when it came in the end.</param>
/// <param name="ThresholdNumber">The version of the limits that judged the value.</param>
/// <param name="InspectionId">The form that is open or that gave the value.</param>
public sealed record EnvironmentPeriodItem(
    DateOnly FirstDay, DateOnly LastDay, DateTimeOffset DueAt, EnvironmentPeriodState State, bool IsLate, decimal? Value,
    string Unit, int? ThresholdNumber, DateTimeOffset? RecordedAt, string? RecordedBy, Guid? InspectionId);
