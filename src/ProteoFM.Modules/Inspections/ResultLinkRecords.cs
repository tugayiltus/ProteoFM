using System.Text.Json.Serialization;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

public enum ResultLinkStatus
{
    Active,
    Expired,
    Revoked,
}

/// <param name="RecipientName">For whom it was made.</param>
/// <param name="Openings">How often it was used.</param>
/// <param name="LastOpenedAt">Empty until somebody uses it.</param>
/// <param name="Version">Has to come back with the withdrawal.</param>
public sealed record ResultLinkItem(
    Guid Id, Guid InspectionId, string RecipientName, string RecipientEmail, ResultLinkStatus Status,
    string? CreatedByName, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, int Openings,
    DateTimeOffset? LastOpenedAt, int Version);

/// <param name="RecipientName">The person who gets the link.</param>
/// <param name="RecipientEmail">Where the person gets it. The application sends nothing there itself.</param>
/// <param name="ValidDays">From 1 to 90. There is no link without an end.</param>
public sealed record NewResultLink(
    string RecipientName, string RecipientEmail, [property: JsonRequired] int ValidDays);

/// <param name="Address">The address with the code. It cannot be read again later.</param>
public sealed record CreatedResultLink(ResultLinkItem Link, string Address);

public sealed record ResultLinkOpeningItem(Guid Id, ResultOpeningKind Kind, DateTimeOffset OpenedAt);

/// <param name="Code">The code from the address of the link.</param>
public sealed record ResultCode(string? Code);

/// <param name="Code">The code from the address of the link.</param>
/// <param name="Language">The language of the printed page.</param>
public sealed record ResultPrint(string? Code, string Language);

/// <summary>A piece of evidence without its file. The pictures stand in the PDF.</summary>
public sealed record SharedEvidence(
    Guid FieldId, EvidenceCategory Category, string? Note, DateTimeOffset CreatedAt, InspectionSignature? Signature);

public sealed record SharedFinding(string Title, FindingSeverity Severity, FindingState State);

/// <summary>
/// What a recipient reads: the result as it was handed in. The corrective work, the people behind the findings and the
/// remarks for the technicians are not in it.
/// </summary>
/// <param name="Heading">The organization, the place and the asset at the hand-in.</param>
/// <param name="ProcedureNumber">The version that was filled.</param>
/// <param name="Definition">Its questions, without what is only for the people of the organization.</param>
/// <param name="Answers">The answers of the questions that were visible.</param>
/// <param name="ConformityScore">In percent. Empty when no item counts.</param>
/// <param name="HasCriticalFailure">Whether a critical item failed, whatever the score is.</param>
/// <param name="ExpiresAt">When this address stops to work.</param>
public sealed record SharedResult(
    InspectionHeading Heading, string ProcedureTitle, int ProcedureNumber, ProcedureDefinition Definition,
    IReadOnlyList<ProcedureAnswer> Answers, IReadOnlyList<SharedEvidence> Evidence, InspectionSummary Summary,
    decimal? ConformityScore, bool HasCriticalFailure, IReadOnlyList<SharedFinding> Findings, string? HandedInByName,
    DateTimeOffset? HandedInAt, DateTimeOffset ExpiresAt)
{
    /// <summary>The same words as on the page of the organization.</summary>
    public string Notice { get; } = ResultNotice.NoSafetyDecision;
}
