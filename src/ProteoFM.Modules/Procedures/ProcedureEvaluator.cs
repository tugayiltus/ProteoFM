using System.Diagnostics;

namespace ProteoFM.Modules.Procedures;

/// <summary>Holds the answers against the rules of a procedure. It neither knows nor stores what the answers are for.</summary>
public static class ProcedureEvaluator
{
    private const int LargestLatitude = 90;
    private const int LargestLongitude = 180;

    /// <summary>
    /// Goes through the fields once, in their order. Conditions only refer to earlier fields, so everything that a condition
    /// needs is known when its turn comes. Only a right answer of a visible field counts in later conditions.
    /// </summary>
    public static ProcedureEvaluation Evaluate(CheckedProcedure procedure, IReadOnlyCollection<ProcedureAnswer> answers)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        ArgumentNullException.ThrowIfNull(answers);
        var entered = answers.ToLookup(answer => answer.FieldId);
        var counted = new Dictionary<Guid, CountedAnswer>();
        var states = new List<FieldState>();
        foreach (var field in procedure.Definition.Sections.SelectMany(section => section.Fields))
        {
            if (field.VisibleWhen is not null && !Holds(field.VisibleWhen, counted))
            {
                states.Add(new FieldState(field.Id, field.Phase, IsVisible: false, IsRequired: false, Fault: null));
                continue;
            }

            var isRequired = field.IsRequired || (field.RequiredWhen is not null && Holds(field.RequiredWhen, counted));
            var given = entered[field.Id].Where(HasContent).ToArray();
            var fault = given switch
            {
                [] => isRequired ? AnswerFault.Missing : null,
                [var answer] => Check(field, answer),
                _ => AnswerFault.Repeated,
            };
            var isOutsideExpected = false;
            if (given is [not NotApplicableAnswer] && fault is null)
            {
                isOutsideExpected = given[0] is NumberAnswer number && NumberScale.Of(field)!.IsOutsideExpected(number.Value);
                counted.Add(field.Id, new CountedAnswer(given[0], isOutsideExpected));
            }

            states.Add(new FieldState(field.Id, field.Phase, IsVisible: true, isRequired, fault, isOutsideExpected));
        }

        var known = states.Select(state => state.FieldId).ToHashSet();
        return new ProcedureEvaluation(
            [.. states], [.. entered.Select(group => group.Key).Where(fieldId => !known.Contains(fieldId))]);
    }

    private static bool Holds(ProcedureCondition condition, Dictionary<Guid, CountedAnswer> counted) => condition switch
    {
        AllCondition all => all.Conditions.All(part => Holds(part, counted)),
        AnyCondition any => any.Conditions.Any(part => Holds(part, counted)),
        FieldCondition comparison => counted.TryGetValue(comparison.FieldId, out var answer) && Holds(comparison, answer),
        _ => throw new UnreachableException(),
    };

    private static bool Holds(FieldCondition comparison, CountedAnswer counted) => (comparison, counted.Answer) switch
    {
        (AnsweredCondition, _) => true,
        (OutsideExpectedCondition, _) => counted.IsOutsideExpected,
        (BooleanCondition boolean, BooleanAnswer given) => given.Value == boolean.Value,
        (OptionCondition option, ChoiceAnswer given) => given.OptionIds.Contains(option.OptionId),
        (NumberCondition number, NumberAnswer given) => number.Comparison switch
        {
            NumberComparison.Equal => given.Value == number.Value,
            NumberComparison.Less => given.Value < number.Value,
            NumberComparison.LessOrEqual => given.Value <= number.Value,
            NumberComparison.Greater => given.Value > number.Value,
            NumberComparison.GreaterOrEqual => given.Value >= number.Value,
            _ => throw new UnreachableException(),
        },
        _ => throw new UnreachableException(),
    };

    internal static bool HasContent(ProcedureAnswer answer) => answer switch
    {
        TextAnswer text => !string.IsNullOrWhiteSpace(text.Value),
        ChoiceAnswer choice => !choice.OptionIds.IsDefaultOrEmpty,
        FileAnswer file => file.FileId != Guid.Empty,
        NotApplicableAnswer without => !string.IsNullOrWhiteSpace(without.Reason),
        _ => true,
    };

    private static AnswerFault? Check(ProcedureField field, ProcedureAnswer answer) => (field, answer) switch
    {
        ({ MayBeNotApplicable: true } or PlaceField, NotApplicableAnswer without) =>
            CheckText(without.Reason, ProcedureLimits.LongestNote),
        (TextField, TextAnswer text) => CheckText(text.Value, ProcedureLimits.LongestTextAnswer),
        (BarcodeField, TextAnswer text) => CheckText(text.Value, ProcedureLimits.LongestBarcode),
        (NumberField or ScoreField, NumberAnswer given) => CheckNumber(NumberScale.Of(field)!, given.Value),
        (CheckboxField or YesNoField, BooleanAnswer) => null,
        (ChoiceField choice, ChoiceAnswer given) => CheckOptions(choice, given),
        (DateField, DateAnswer) => null,
        (PlaceField, PlaceAnswer place) => CheckPlace(place),
        (MediaField media, FileAnswer file) => CheckFile(media, file),
        _ => AnswerFault.WrongType,
    };

    private static AnswerFault? CheckText(string text, int longest)
    {
        if (text.Length > longest)
        {
            return AnswerFault.TooLong;
        }

        return text.Contains(ProcedureLimits.ForbiddenCharacter, StringComparison.Ordinal)
            ? AnswerFault.ForbiddenCharacter
            : null;
    }

    private static AnswerFault? CheckNumber(NumberScale scale, decimal value)
    {
        if (!scale.IsWithinLimits(value))
        {
            return AnswerFault.OutsideLimits;
        }

        return scale.FitsPrecision(value) ? null : AnswerFault.TooPrecise;
    }

    private static AnswerFault? CheckOptions(ChoiceField field, ChoiceAnswer answer)
    {
        var known = field.Options.Select(option => option.Id).ToHashSet();
        if (!answer.OptionIds.All(known.Contains))
        {
            return AnswerFault.UnknownOption;
        }

        var most = field is SingleChoiceField ? 1 : answer.OptionIds.Distinct().Count();
        return answer.OptionIds.Length > most ? AnswerFault.TooManyOptions : null;
    }

    private static AnswerFault? CheckPlace(PlaceAnswer answer) =>
        Math.Abs(answer.Latitude) > LargestLatitude || Math.Abs(answer.Longitude) > LargestLongitude
            || answer.AccuracyMeters < 0
            ? AnswerFault.OutsideLimits
            : null;

    private static AnswerFault? CheckFile(MediaField field, FileAnswer answer)
    {
        if (!field.ContentTypes.Contains(answer.ContentType, StringComparer.OrdinalIgnoreCase))
        {
            return AnswerFault.WrongContentType;
        }

        return answer.Bytes <= 0 || answer.Bytes > field.LargestBytes ? AnswerFault.WrongFileSize : null;
    }

    /// <summary>A right answer of a visible field.</summary>
    private sealed record CountedAnswer(ProcedureAnswer Answer, bool IsOutsideExpected);
}
