using System.Text.Json.Serialization;
using ProteoFM.Modules.Files;

namespace ProteoFM.Modules.Security;

/// <param name="FacilityId">Only those of one facility.</param>
/// <param name="State">Only those in one state. Empty for all that are not closed.</param>
/// <param name="Severity">Only those of one severity.</param>
/// <param name="IncludesClosed">Whether the list has the closed ones too, when no state is asked for.</param>
public sealed record IncidentFilter(
    Guid? FacilityId = null, IncidentState? State = null, IncidentSeverity? Severity = null, bool IncludesClosed = false);

/// <param name="LocationId">The place. Empty when it is the whole facility.</param>
/// <param name="Path">The names from the facility down to the place.</param>
/// <param name="ReportedByName">Null when the person is not a member any more.</param>
/// <param name="HolderName">Who answers for it now. Null when the person is not a member any more.</param>
/// <param name="FirstResponseAt">Empty as long as nobody has answered.</param>
public sealed record IncidentItem(
    Guid Id, Guid FacilityId, Guid? LocationId, IReadOnlyList<string> Path, string TimeZone, string Title,
    IncidentSeverity Severity, IncidentState State, DateTimeOffset OccurredAt, DateTimeOffset ReportedAt,
    string? ReportedByName, string? HolderName, DateTimeOffset? FirstResponseAt);

/// <param name="AuthorName">Null when the person is not a member any more.</param>
public sealed record IncidentEntryItem(
    Guid Id, IncidentEntryKind Kind, string? Text, string? AuthorName, DateTimeOffset CreatedAt);

/// <param name="File">Empty when the file was harmful and is gone.</param>
/// <param name="AddedByName">Null when the person is not a member any more.</param>
public sealed record IncidentEvidenceItem(Guid Id, FileItem? File, string? AddedByName, DateTimeOffset AddedAt);

/// <param name="Recipients">How many people were told. It is 0 when the level had nobody.</param>
public sealed record IncidentNoticeItem(IncidentNoticeLevel Level, int Recipients, DateTimeOffset SentAt);

/// <param name="Entries">What happened since, the first one first.</param>
/// <param name="Notices">The chain of notices so far.</param>
/// <param name="NextNoticeAt">When the next level is told, as long as nobody answers.</param>
/// <param name="CanReview">Whether the reader supervises the facility, and neither recorded nor answered the incident.</param>
/// <param name="Version">Goes back with the review.</param>
public sealed record IncidentDetails(
    Guid Id, IncidentItem Item, string Description, DateTimeOffset? ResolvedAt, DateTimeOffset? ClosedAt,
    IReadOnlyList<IncidentEntryItem> Entries, IReadOnlyList<IncidentEvidenceItem> Files,
    IReadOnlyList<IncidentNoticeItem> Notices, DateTimeOffset? NextNoticeAt, bool CanReview, int Version);

/// <param name="LocationId">The place in the facility. Empty for the whole facility.</param>
/// <param name="OccurredAt">When it happened. Empty for now.</param>
public sealed record NewIncident(
    [property: JsonRequired] Guid FacilityId, Guid? LocationId, [property: JsonRequired] IncidentSeverity Severity,
    string Title, string Description, DateTimeOffset? OccurredAt);

/// <param name="Text">What somebody did.</param>
public sealed record IncidentAnswer(string Text);

/// <param name="Version">The version that the supervisor saw.</param>
/// <param name="IsAccepted">Closes the incident. Otherwise it goes back to the guards.</param>
/// <param name="Text">Needed when it goes back.</param>
public sealed record IncidentReview(
    [property: JsonRequired] int Version, [property: JsonRequired] bool IsAccepted, string? Text);

/// <summary>Where a handover stands.</summary>
public enum HandoverState
{
    Waiting,
    Accepted,
    Withdrawn,
}

/// <param name="FromName">Null when the person is not a member any more.</param>
/// <param name="ToName">Null when the person is not a member any more.</param>
/// <param name="Incidents">How many went over, or how many would go over now.</param>
public sealed record HandoverItem(
    Guid Id, Guid FacilityId, string FacilityName, string TimeZone, string Shift, string? FromName, string? ToName,
    HandoverState State, DateTimeOffset CreatedAt, DateTimeOffset? AcceptedAt, int Incidents);

/// <param name="Incidents">Those that went over. While the handover waits, every incident that is open now.</param>
/// <param name="CanAccept">Whether the reader is the receiver of a handover that waits.</param>
/// <param name="CanWithdraw">Whether the reader gave it or supervises the facility, and it waits.</param>
public sealed record HandoverDetails(
    Guid Id, HandoverItem Item, string? Note, IReadOnlyList<IncidentItem> Incidents, bool CanAccept, bool CanWithdraw);

/// <param name="Shift">What the people call the shift that ends.</param>
/// <param name="ToUserId">Who takes over. That person has to accept.</param>
public sealed record NewHandover(
    [property: JsonRequired] Guid FacilityId, string Shift, [property: JsonRequired] Guid ToUserId, string? Note);

/// <param name="IncidentIds">Every incident that the receiver saw. The answer is 409 when another one is open.</param>
public sealed record HandoverAcceptance(IReadOnlyList<Guid> IncidentIds);

/// <param name="IsPresent">Only visitors who are in the building, or only those who left.</param>
public sealed record VisitorFilter(Guid? FacilityId = null, bool? IsPresent = null);

/// <param name="HostName">Null when the visit is for nobody special or the person is not a member any more.</param>
/// <param name="ClearAt">When the row is deleted.</param>
public sealed record VisitorItem(
    Guid Id, Guid FacilityId, string FacilityName, string TimeZone, string Name, string? HostName, DateTimeOffset ArrivedAt,
    DateTimeOffset? LeftAt, DateTimeOffset ClearAt);

/// <param name="HostUserId">The member whom the visit is for.</param>
public sealed record NewVisitor([property: JsonRequired] Guid FacilityId, string Name, Guid? HostUserId);

/// <param name="HandlesIncidents">Whether the person can take over a shift.</param>
public sealed record SecurityPerson(Guid UserId, string Name, bool HandlesIncidents);
