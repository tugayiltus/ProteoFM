using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <summary>Why a question that applies counts as not answered.</summary>
public enum GapReason
{
    /// <summary>It has to be answered, and the inspection cannot be handed in without it.</summary>
    Required,

    /// <summary>It may stay empty, and nobody has answered it.</summary>
    LeftEmpty,

    /// <summary>It was answered with a failure, and the photo that it then needs is missing.</summary>
    PhotoMissing,

    /// <summary>The scan refused its file.</summary>
    FileRefused,

    /// <summary>There is an answer, and it breaks a rule of the question.</summary>
    NotValid,
}

/// <summary>A question that applies and is not answered.</summary>
/// <param name="Label">The words of the version that was filled.</param>
/// <param name="IsRequired">Whether it blocks the hand-in.</param>
public sealed record UnansweredQuestion(Guid FieldId, string? ItemCode, string Label, bool IsRequired, GapReason Reason);

/// <summary>A question that somebody marked as not applicable, with the reason.</summary>
public sealed record NotApplicableQuestion(Guid FieldId, string? ItemCode, string Label, string Reason);

/// <summary>How much of a form is filled. It says nothing about whether the answers are good.</summary>
/// <param name="Answered">The questions that apply and are answered.</param>
/// <param name="Applicable">The visible questions, without those that were marked as not applicable.</param>
/// <param name="Percent">
/// In whole percent. Empty when no question applies. It is 100 only when nothing is left.
/// </param>
public sealed record InspectionCompletion(int Answered, int Applicable, int? Percent)
{
    private const int Whole = 100;

    public static InspectionCompletion Of(int answered, int applicable) => new(
        answered, applicable, applicable == 0 ? null : PercentOf(answered, applicable));

    private static int PercentOf(int answered, int applicable)
    {
        var rounded = (int)decimal.Round((decimal)answered / applicable * Whole, MidpointRounding.AwayFromZero);
        return answered < applicable ? Math.Min(rounded, Whole - 1) : Whole;
    }
}

/// <summary>What is filled in a form and what is not. The score and the failures stand in <see cref="InspectionResult"/>.</summary>
/// <param name="Unanswered">Also the questions that may stay empty, in the order of the procedure.</param>
public sealed record InspectionSummary(
    InspectionCompletion Completion, IReadOnlyList<UnansweredQuestion> Unanswered,
    IReadOnlyList<NotApplicableQuestion> NotApplicable)
{
    /// <param name="procedure">The version that was filled.</param>
    /// <param name="answers">What was evaluated.</param>
    /// <param name="evaluation">What the server says about these answers.</param>
    /// <param name="refusedFieldIds">The questions with a file that the scan refused.</param>
    /// <param name="photolessFieldIds">The failed questions without the photo that they need.</param>
    public static InspectionSummary Of(
        CheckedProcedure procedure, IReadOnlyCollection<ProcedureAnswer> answers, ProcedureEvaluation evaluation,
        IReadOnlyCollection<Guid> refusedFieldIds, IReadOnlyCollection<Guid> photolessFieldIds)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(refusedFieldIds);
        ArgumentNullException.ThrowIfNull(photolessFieldIds);
        var states = evaluation.Fields.ToDictionary(state => state.FieldId);
        var given = answers.Where(ProcedureEvaluator.HasContent).ToLookup(answer => answer.FieldId);
        var unanswered = new List<UnansweredQuestion>();
        var notApplicable = new List<NotApplicableQuestion>();
        var applicable = 0;
        foreach (var field in procedure.Definition.Sections.SelectMany(section => section.Fields))
        {
            var state = states[field.Id];
            if (field is PictureField || !state.IsVisible)
            {
                continue;
            }

            if (state.Fault is null && given[field.Id].FirstOrDefault() is NotApplicableAnswer skipped)
            {
                notApplicable.Add(new NotApplicableQuestion(field.Id, field.ItemCode, field.Label, skipped.Reason));
                continue;
            }

            applicable++;
            if (ReasonOf(state) is { } reason)
            {
                unanswered.Add(new UnansweredQuestion(
                    field.Id, field.ItemCode, field.Label, state.IsRequired || reason == GapReason.PhotoMissing, reason));
            }
        }

        return new InspectionSummary(
            InspectionCompletion.Of(applicable - unanswered.Count, applicable), unanswered, notApplicable);

        GapReason? ReasonOf(FieldState state)
        {
            var hasAnswer = given[state.FieldId].Any();
            return state switch
            {
                { Fault: not (null or AnswerFault.Missing) } => GapReason.NotValid,
                _ when !hasAnswer && refusedFieldIds.Contains(state.FieldId) => GapReason.FileRefused,
                { IsRequired: true } when !hasAnswer => GapReason.Required,
                _ when !hasAnswer => GapReason.LeftEmpty,
                _ when photolessFieldIds.Contains(state.FieldId) => GapReason.PhotoMissing,
                _ => null,
            };
        }
    }

    internal static InspectionSummary Of(InspectionForm form) => Of(
        form.Procedure, form.Given, form.Evaluation,
        [.. form.Evidence.Where(piece => piece.IsRefused).Select(piece => piece.Row.FieldId).Distinct()],
        [.. InspectionHandIn.FaultsOf(form).Where(entry => entry.Fault == AnswerFault.PhotoMissing).Select(entry => entry.FieldId)]);
}
