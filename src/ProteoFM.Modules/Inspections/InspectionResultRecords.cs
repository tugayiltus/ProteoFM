using ProteoFM.Modules.Findings;

namespace ProteoFM.Modules.Inspections;

/// <summary>What was found, who takes care of it, and what was done about it.</summary>
/// <param name="Corrections">The newest first. A correction that did not hold stays readable.</param>
public sealed record ResultFinding(FindingItem Item, IReadOnlyList<ResultCorrection> Corrections);

public sealed record ResultCorrection(string RootCause, string Correction, string? Prevention, DateTimeOffset CorrectedAt);

/// <summary>
/// Everything about one inspection on one page. How much is filled, how good the answers are, and whether a critical item
/// failed are three values, and none of them changes another.
/// </summary>
/// <param name="Inspection">The answers, the evidence with the signatures, and the score.</param>
/// <param name="Summary">How much is filled, and every question that is not.</param>
/// <param name="ConformityScore">In percent. Empty when no item counts.</param>
/// <param name="HasCriticalFailure">Whether a critical item failed, whatever the score is.</param>
/// <param name="Findings">What the reader may see of what it brought up.</param>
/// <param name="Solution">What was done in the work of the inspection. Empty without work, and until somebody wrote it.</param>
/// <param name="DurationMinutes">Whole minutes from the start to the hand-in. Empty until the hand-in.</param>
public sealed record InspectionResultPage(
    InspectionDetails Inspection, InspectionSummary Summary, decimal? ConformityScore, bool HasCriticalFailure,
    IReadOnlyList<ResultFinding> Findings, string? Solution, int? DurationMinutes)
{
    /// <summary>
    /// What the page has to say in words: it shows what was recorded against the limits of the organization, and does not
    /// decide that a product is safe.
    /// </summary>
    public string Notice { get; } = ResultNotice.NoSafetyDecision;
}

internal static class ResultNotice
{
    public const string NoSafetyDecision = "inspection.no_safety_decision";
}
