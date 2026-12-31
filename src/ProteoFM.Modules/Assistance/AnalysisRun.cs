using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assistance;

/// <summary>What the help explains.</summary>
public enum InsightKind
{
    /// <summary>The values of one measurement in a period.</summary>
    Measurement,

    /// <summary>The totals of a report that the person can open.</summary>
    Report,

    /// <summary>The answers of one inspection.</summary>
    Inspection,
}

public enum AnalysisState
{
    /// <summary>The answer is awaited.</summary>
    Waiting,

    Done,

    /// <summary>The server gave no answer that can be used.</summary>
    Failed,

    /// <summary>The answer was thrown away. <see cref="AnalysisRun.Refusal"/> says why.</summary>
    Refused,

    /// <summary>The organization turned the help off before anything was sent.</summary>
    Off,

    /// <summary>The server may not see the data, because it is sensitive now.</summary>
    Withheld,
}

/// <summary>Why the text of the server was thrown away.</summary>
public enum InsightRefusal
{
    /// <summary>It names a number that is not one of the facts.</summary>
    UnknownNumber,
}

public enum InsightDecision
{
    Open,

    /// <summary>The run is a note now.</summary>
    Accepted,

    Rejected,
}

/// <summary>Something that the program counted. It never comes from the text of a server.</summary>
/// <param name="Key">Which sentence of the template it is.</param>
/// <param name="Text">The sentence in the language of the run.</param>
/// <param name="Number">The value, when the sentence has one.</param>
/// <param name="Unit">The unit or the currency of the value.</param>
/// <param name="Subject">The question or the report that it is about.</param>
public sealed record InsightFact(string Key, string Text, decimal? Number = null, string? Unit = null, string? Subject = null);

/// <summary>What a report was asked for.</summary>
public sealed record InsightReport(string Id, Guid? FacilityId = null, Guid? TeamId = null, Guid? AssetId = null);

/// <summary>
/// One explanation that a person asked for (ADR-0085). The facts are made by the program and the possible explanations by a
/// server, and the two are never mixed. An accepted run is a note of the person and is kept.
/// </summary>
public sealed class AnalysisRun : ITenantOwned
{
    /// <summary>The name of the record in the audit events.</summary>
    internal const string Subject = "analysis_run";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required InsightKind Kind { get; init; }

    public Guid? MeterId { get; init; }

    public Guid? InspectionId { get; init; }

    /// <summary>The report with its filter.</summary>
    public InsightReport? Report { get; init; }

    /// <summary>The first day at the site. Null when the source has no days.</summary>
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    /// <summary>The unit of the measurement or the report.</summary>
    public string? Unit { get; init; }

    public required string Language { get; init; }

    /// <summary>When the data was read.</summary>
    public required DateTimeOffset ReadAt { get; init; }

    /// <summary>The readings, the rows of the report or the inspection.</summary>
    public required Guid[] SourceIds { get; init; }

    /// <summary>The work around the source. It decides whether the data is sensitive.</summary>
    public required Guid[] WorkIds { get; init; }

    /// <summary>The procedures of the inspections around the source. A sensitive one makes the data sensitive.</summary>
    public required Guid[] ProcedureIds { get; init; }

    /// <summary>False when the work behind the numbers cannot be found. Then the data counts as sensitive.</summary>
    public required bool IsOriginKnown { get; init; }

    /// <summary>Changes with every change of the source.</summary>
    public required byte[] Digest { get; init; }

    public required List<InsightFact> Facts { get; init; }

    /// <summary>Questions without an answer.</summary>
    public required List<string> Unanswered { get; init; }

    public required AnalysisState State { get; set; }

    public InsightRefusal? Refusal { get; set; }

    /// <summary>What the server calls its model.</summary>
    public string? Model { get; set; }

    /// <summary>The version of the words around the data.</summary>
    public required int PromptVersion { get; init; }

    /// <summary>What the server wrote. It stays as it came.</summary>
    public required List<string> Explanations { get; set; }

    /// <summary>The draft of the note, which the person can change.</summary>
    public string? Text { get; set; }

    public InsightDecision Decision { get; set; }

    /// <summary>Why it was rejected.</summary>
    public string? Reason { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>The person. Nobody else opens a run that is not a note.</summary>
    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
