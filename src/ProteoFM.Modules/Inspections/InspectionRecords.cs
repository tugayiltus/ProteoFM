using System.Text.Json.Serialization;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Begins the form of a work order, or plans an inspection that stands alone.</summary>
/// <param name="WorkOrderId">Work in progress with a procedure. All other values then stay empty.</param>
/// <param name="FacilityId">Where an inspection that stands alone takes place.</param>
/// <param name="LocationId">A place in the facility.</param>
/// <param name="AssetId">An asset of the facility.</param>
/// <param name="Procedure">What an inspection that stands alone asks.</param>
/// <param name="AssigneeId">
/// The membership of the technician who fills an inspection that stands alone. Without it a technician fills it themselves.
/// </param>
/// <param name="DueAt">When it should be handed in.</param>
public sealed record NewInspection(
    Guid? WorkOrderId = null, Guid? FacilityId = null, Guid? LocationId = null, Guid? AssetId = null,
    ProcedureChoice? Procedure = null, Guid? AssigneeId = null, DateTimeOffset? DueAt = null);

/// <param name="Version">The version the person has seen.</param>
/// <param name="Reason">Why nobody fills it any more.</param>
public sealed record InspectionCancellation([property: JsonRequired] int Version, string Reason);

/// <summary>What the lists can be narrowed to.</summary>
public enum InspectionState
{
    /// <summary>Not handed in and not cancelled, also when it is late.</summary>
    Open,

    /// <summary>Open, and the due time has passed.</summary>
    Late,
    HandedIn,
    Cancelled,
}

/// <param name="Mine">Only those that the reader fills.</param>
/// <param name="State">Empty: all.</param>
/// <param name="FacilityId">Only those of one facility.</param>
/// <param name="WorkOrderId">Only those of one work order.</param>
public sealed record InspectionFilter(
    bool Mine = false, InspectionState? State = null, Guid? FacilityId = null, Guid? WorkOrderId = null);

/// <summary>The work that an inspection belongs to.</summary>
public sealed record InspectedWork(Guid Id, string Number, string Title);

/// <param name="IsLate">It is open and its due time has passed.</param>
/// <param name="Work">Empty when it stands alone.</param>
/// <param name="Path">The names from the facility down to the place.</param>
/// <param name="AssigneeName">Null when nobody has the work, or the person is not a member any more.</param>
/// <param name="TimeZone">The one of the facility.</param>
/// <param name="Score">In percent. Empty until the hand-in, and when no item counts.</param>
/// <param name="IsNonconforming">Whether a critical item failed. Empty until the hand-in.</param>
/// <param name="IsConforming">
/// Whether it counts as conforming now. Empty until the hand-in. No while a critical finding of it is not verified.
/// </param>
/// <param name="RoundId">The round that it belongs to.</param>
/// <param name="LastControlOf">The finished work that it looks at once more.</param>
/// <param name="IsCleaningRound">Whether that round is one of cleaning, which has a page of its own.</param>
/// <param name="IsPatrolRound">The same for a patrol.</param>
public sealed record InspectionItem(
    Guid Id, InspectionStatus Status, bool IsLate, BoundProcedure Procedure, InspectedWork? Work, Guid FacilityId,
    IReadOnlyList<string> Path, AssetReference? Asset, string? AssigneeName, DateTimeOffset? DueAt, string TimeZone,
    DateTimeOffset? StartedAt, DateTimeOffset? HandedInAt, decimal? Score, bool? IsNonconforming,
    bool? IsConforming, int Version, Guid? RoundId, InspectedWork? LastControlOf, bool IsCleaningRound, bool IsPatrolRound);

/// <summary>The present answer of one field.</summary>
/// <param name="Version">How often it was changed. The next change names it.</param>
/// <param name="Answer">Empty when it was taken back, or when the field is hidden now.</param>
/// <param name="AnsweredByName">Null when the person is not a member any more.</param>
public sealed record InspectionAnswerItem(
    Guid FieldId, int Version, ProcedureAnswer? Answer, string? AnsweredByName, DateTimeOffset AnsweredAt);

/// <param name="Version">The version of the answer that the person has seen, 0 when there was none.</param>
/// <param name="Answer">The new answer. Empty takes the answer back.</param>
public sealed record InspectionAnswerChange(int Version, ProcedureAnswer? Answer);

/// <summary>What stands with the picture of a signature. It is no qualified electronic signature.</summary>
/// <param name="Role">In which role the person signed, in their own words.</param>
/// <param name="Declaration">What the person declared.</param>
/// <param name="AnswersVersion">The state of the answers that it covers.</param>
/// <param name="IsCurrent">Nothing has changed since. Otherwise a new signature is needed.</param>
public sealed record InspectionSignature(
    string Role, string Declaration, int AnswersVersion, DateTimeOffset SignedAt, bool IsCurrent);

/// <summary>What a piece of evidence is.</summary>
public enum EvidenceCategory
{
    /// <summary>As it was taken.</summary>
    Photo,

    /// <summary>A copy of a photo with arrows, lines or words on it. Its original stays as it is.</summary>
    MarkedPhoto,
    Sound,
    File,
    Signature,
}

/// <param name="OriginalId">The piece that this one is a marked copy of.</param>
/// <param name="IsShown">
/// It counts, and it is the copy that stands for its photo: the newest marked one, or the original when there is none.
/// Of a signature it says whether it is given and covers the present answers.
/// </param>
/// <param name="File">Empty when the scan refused the file and it is gone.</param>
/// <param name="RemovedAt">When it was taken away. It then counts for nothing and stays readable.</param>
/// <param name="Signature">Only with a question for a signature, and only when it was declared.</param>
/// <param name="Marks">What was drawn on a marked copy. Empty when nobody has named it.</param>
public sealed record InspectionEvidenceItem(
    Guid Id, Guid FieldId, int Version, EvidenceCategory Category, Guid? OriginalId, bool IsShown, FileItem? File,
    string? Note, string? CreatedByName, DateTimeOffset CreatedAt, DateTimeOffset? RemovedAt, InspectionSignature? Signature,
    IReadOnlyList<PhotoMark> Marks);

/// <param name="Version">The version of the piece that the person has seen.</param>
/// <param name="Note">What it shows. Empty takes the note away.</param>
/// <param name="Marks">What was drawn on a marked copy. It is named once and never changes. Empty leaves it as it is.</param>
public sealed record InspectionEvidenceNote(
    [property: JsonRequired] int Version, string? Note, IReadOnlyList<PhotoMark>? Marks = null);

/// <param name="AnswersVersion">The state of the answers that the person has seen.</param>
/// <param name="Role">In which role the person signs.</param>
/// <param name="Declaration">What the person declares.</param>
public sealed record InspectionDeclaration([property: JsonRequired] int AnswersVersion, string Role, string Declaration);

/// <param name="DocumentId">The document of the step that the person looked at. Empty only when the step has none.</param>
/// <param name="VideoId">The video of the step that the person looked at. Empty only when the step has none.</param>
public sealed record InspectionReviewChange(Guid? DocumentId = null, Guid? VideoId = null);

/// <summary>What a person confirmed. It is their word and no proof that they are qualified.</summary>
/// <param name="ReviewedByName">Null when the person is not a member any more.</param>
/// <param name="IsMine">Whether the reader is that person. Only their own word counts when they hand in.</param>
public sealed record InspectionReviewItem(
    Guid FieldId, Guid? DocumentId, Guid? VideoId, string? ReviewedByName, DateTimeOffset ReviewedAt, bool IsMine);

/// <summary>What the work that follows a failed item needs.</summary>
/// <param name="FieldId">An item that failed. Each one can stand here once.</param>
/// <param name="Serial">The piece that the work is about. This work has to have it, or its asset.</param>
/// <param name="NeedsService">Whether a company from outside is needed. Nothing is ordered by it.</param>
public sealed record FollowUpNeed([property: JsonRequired] Guid FieldId, string? Serial = null, bool NeedsService = false);

/// <param name="Version">The inspection as the person has seen it.</param>
public sealed record InspectionSubmission(
    [property: JsonRequired] int Version, IReadOnlyList<FollowUpNeed>? FollowUps = null);

/// <param name="Item">What the lists show too.</param>
/// <param name="Answers">One for each field that was ever answered.</param>
/// <param name="Evidence">The photos, files and signatures of the fields that are visible now.</param>
/// <param name="Fields">What the server says about each field with these answers, in the order of the procedure.</param>
/// <param name="Result">The score and the failures with these answers. It is final when the inspection is handed in.</param>
/// <param name="AnswersVersion">The state of the answers and their evidence. A signature names it.</param>
/// <param name="HandedInByName">Null when the person is not a member any more.</param>
/// <param name="CanStart">The reader fills it and has not begun.</param>
/// <param name="CanAnswer">The reader fills it now. For work, the work has to be in progress.</param>
/// <param name="CanCancel">The reader plans in the facility, and it is open.</param>
/// <param name="Reviews">Who looked at the document and the video of which step.</param>
public sealed record InspectionDetails(
    Guid Id, int Version, InspectionItem Item, IReadOnlyList<InspectionAnswerItem> Answers,
    IReadOnlyList<InspectionEvidenceItem> Evidence, IReadOnlyList<FieldState> Fields, InspectionResult Result,
    int AnswersVersion, string? CreatedByName, DateTimeOffset CreatedAt, string? HandedInByName,
    DateTimeOffset? CancelledAt, string? CancelReason, bool CanStart, bool CanAnswer, bool CanCancel,
    IReadOnlyList<InspectionReviewItem> Reviews);
