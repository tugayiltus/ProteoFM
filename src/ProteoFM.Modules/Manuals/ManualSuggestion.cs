using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Manuals;

/// <param name="Page">Where the quote stands in the file, counted from 1.</param>
/// <param name="Quote">The words of the manual that the server named for this step.</param>
/// <param name="IsQuoteChecked">
/// Whether this installation compared the quote with the text of the file. It cannot read a PDF, so this is false, and the
/// person compares the page.
/// </param>
public sealed record SuggestedStep(
    Guid Id, string Label, string? Instructions, int Page, string Quote, bool IsQuoteChecked);

/// <summary>
/// The steps that a server found in one edition of a manual for one asset. They change nothing until a person copies some of
/// them into the draft of a procedure (ADR-0086).
/// </summary>
public sealed class ManualSuggestion : ITenantOwned
{
    internal const string Subject = "manual_suggestion";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Whoever plans work at its site sees the suggestion.</summary>
    public required Guid AssetId { get; init; }

    public required Guid ManualId { get; init; }

    /// <summary>The language that the steps are wanted in. The quote stays in the language of the manual.</summary>
    public required string Language { get; init; }

    public AssistanceState State { get; set; }

    public required List<SuggestedStep> Steps { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The draft that got some of the steps. A suggestion is copied once.</summary>
    public Guid? ProcedureId { get; set; }

    public DateTimeOffset? CopiedAt { get; set; }

    public int Version { get; set; } = 1;
}
