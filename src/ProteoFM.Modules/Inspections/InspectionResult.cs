using System.Collections.Immutable;

using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <summary>What the answers amount to.</summary>
/// <param name="Score">The points in percent of the highest possible ones. Empty when no item counts.</param>
/// <param name="Points">What the answers bring: the share of each item times its weight.</param>
/// <param name="HighestPoints">The weights of all visible items that were not marked as not applicable.</param>
/// <param name="FailedFieldIds">The items that failed, in the order of the procedure.</param>
/// <param name="CriticalFieldIds">The failed items that are critical.</param>
/// <param name="IsNonconforming">A critical item failed, whatever the score is.</param>
public sealed record InspectionResult(
    decimal? Score, decimal Points, int HighestPoints, ImmutableArray<Guid> FailedFieldIds,
    ImmutableArray<Guid> CriticalFieldIds, bool IsNonconforming)
{
    private const int Percent = 100;
    private const int Digits = 2;

    /// <summary>Only a right answer of a visible field counts, as in the conditions.</summary>
    /// <param name="procedure">The version with the weights.</param>
    /// <param name="answers">What was evaluated.</param>
    /// <param name="evaluation">What the server says about these answers.</param>
    public static InspectionResult Of(
        CheckedProcedure procedure, IReadOnlyCollection<ProcedureAnswer> answers, ProcedureEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(evaluation);
        var states = evaluation.Fields.ToDictionary(state => state.FieldId);
        var points = 0m;
        var highest = 0;
        var failed = ImmutableArray.CreateBuilder<Guid>();
        var critical = ImmutableArray.CreateBuilder<Guid>();
        foreach (var field in procedure.Definition.Sections.SelectMany(section => section.Fields).Where(ItemJudge.CanWeigh))
        {
            var state = states[field.Id];
            var answer = state.Fault is null
                ? answers.SingleOrDefault(answer => answer.FieldId == field.Id && ProcedureEvaluator.HasContent(answer))
                : null;
            if (!state.IsVisible || answer is NotApplicableAnswer)
            {
                continue;
            }

            var weight = field.Weight ?? 0;
            highest += weight;
            if (answer is null)
            {
                continue;
            }

            var (share, hasFailed) = ItemJudge.Judge(field, answer);
            points += share * weight;
            if (!hasFailed)
            {
                continue;
            }

            failed.Add(field.Id);
            if (field.IsCritical == true)
            {
                critical.Add(field.Id);
            }
        }

        return new InspectionResult(
            highest == 0 ? null : Round(points / highest * Percent), Round(points), highest, failed.ToImmutable(),
            critical.ToImmutable(), critical.Count > 0);
    }

    /// <returns>Null when nothing counts.</returns>
    internal static decimal? MeanOf(IReadOnlyCollection<decimal> scores) =>
        scores.Count == 0 ? null : Round(scores.Average());

    internal static decimal Round(decimal value) => decimal.Round(value, Digits, MidpointRounding.AwayFromZero);
}
