using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assistance;

/// <summary>What a suggestion was made from.</summary>
public enum SuggestionKind
{
    Text,
    Recording,
    Picture,

    /// <summary>An alarm of a measurement.</summary>
    Measurement,

    Finding,
}

public enum SuggestionState
{
    Open,
    Approved,
    Rejected,
}

/// <summary>
/// The draft of a work order. It is no work: a person corrects it, and only the approval of a person makes work of it
/// (ADR-0080). It has no field for the cause of a failure, so nothing here can state one.
/// </summary>
public sealed class Suggestion : ITenantOwned
{
    public const string Subject = "suggestion";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required SuggestionKind Kind { get; init; }

    /// <summary>The recording. The draft of a request can be deleted, so this can lead nowhere later.</summary>
    public Guid? TranscriptId { get; init; }

    /// <summary>The picture. Null after the scanner refused it and its quarantine ended.</summary>
    public Guid? FileId { get; set; }

    public Guid? FindingId { get; init; }

    public Guid? AlarmId { get; init; }

    /// <summary>The words of the source as they were when the suggestion was made.</summary>
    public required string SourceText { get; init; }

    /// <summary>The version of the source that the suggestion was made from.</summary>
    public required int SourceVersion { get; init; }

    /// <summary>Always the value of the field with the same name. It decides who sees the suggestion.</summary>
    public Guid? CategoryId { get; set; }

    /// <summary>Always the value of the field with the same name. It decides who sees the suggestion.</summary>
    public Guid? WorkTypeId { get; set; }

    public required string Language { get; init; }

    public required SuggestionState State { get; set; }

    /// <summary>How far the server came that drafts work.</summary>
    public required AssistanceState Draft { get; set; }

    /// <summary>One for each of <see cref="SuggestionFields.All"/>, also when it has no value.</summary>
    public required List<SuggestedField> Fields { get; set; }

    /// <summary>A person, or the source itself, said which asset it is, or that there is none.</summary>
    public bool IsAssetDecided { get; set; }

    /// <summary>The procedures and solutions that the server may see. The person who made the suggestion could see them.</summary>
    public required Guid[] OfferedGrounds { get; set; }

    /// <summary>Those of them that the server leaned on.</summary>
    public required Guid[] CitedGrounds { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>What a person decided. It is written once and never changed.</summary>
public sealed class SuggestionDecision : ITenantOwned
{
    public required Guid SuggestionId { get; init; }

    public required Guid TenantId { get; init; }

    public required bool IsApproved { get; init; }

    /// <summary>Set exactly for an approval.</summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>True when there was work for the same matter already, so the approval led to that.</summary>
    public required bool IsExistingWork { get; init; }

    /// <summary>Set exactly for a rejection.</summary>
    public string? Reason { get; init; }

    /// <summary>The fields that differ from what was suggested.</summary>
    public required List<string> Changes { get; init; }

    public required Guid DecidedBy { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }
}
