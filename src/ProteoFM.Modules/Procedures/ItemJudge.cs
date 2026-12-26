using System.Diagnostics;

namespace ProteoFM.Modules.Procedures;

/// <summary>Tells which items can pass or fail, and what a right answer is worth.</summary>
internal static class ItemJudge
{
    /// <summary>The highest share of its weight that an item can bring.</summary>
    private const decimal FullShare = 1;

    public static bool CanFail(ProcedureField field) => field switch
    {
        YesNoField or CheckboxField => true,
        SingleChoiceField choice => IsPassFail(choice),
        _ => NumberScale.Of(field) is { Expected: not null },
    };

    /// <summary>Points can count without a range that says when they are too few.</summary>
    public static bool CanWeigh(ProcedureField field) => field is ScoreField || CanFail(field);

    /// <param name="field">An item that can be weighed.</param>
    /// <param name="answer">A right answer of it.</param>
    /// <returns>The share of the weight, and whether the item failed.</returns>
    public static (decimal Share, bool HasFailed) Judge(ProcedureField field, ProcedureAnswer answer)
    {
        if (answer is NumberAnswer number)
        {
            var hasFailed = NumberScale.Of(field)!.IsOutsideExpected(number.Value);
            return field is ScoreField score
                ? ((number.Value - score.Minimum) / (score.Maximum - score.Minimum), hasFailed)
                : (hasFailed ? 0 : FullShare, hasFailed);
        }

        var passed = answer switch
        {
            BooleanAnswer boolean => boolean.Value,
            ChoiceAnswer choice => choice.OptionIds.Contains(PassFail.PassedId),
            _ => throw new UnreachableException(),
        };
        return (passed ? FullShare : 0, !passed);
    }

    private static bool IsPassFail(SingleChoiceField field) => !field.Options.IsDefault
        && field.Options.Present().Select(option => option.Id).ToHashSet().SetEquals([PassFail.PassedId, PassFail.FailedId]);
}
