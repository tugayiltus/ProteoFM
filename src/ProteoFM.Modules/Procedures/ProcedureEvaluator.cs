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
        var counted = new Dictionary<Guid, ProcedureAnswer>();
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
            if (given.Length == 1 && fault is null)
            {
                counted.Add(field.Id, given[0]);
            }

            states.Add(new FieldState(field.Id, field.Phase, IsVisible: true, isRequired, fault));
        }

        var known = states.Select(state => state.FieldId).ToHashSet();
        return new ProcedureEvaluation(
            [.. states], [.. entered.Select(group => group.Key).Where(fieldId => !known.Contains(fieldId))]);
    }

    private static bool Holds(ProcedureCondition condition, Dictionary<Guid, ProcedureAnswer> counted) => condition switch
    {
        AllCondition all => all.Conditions.All(part => Holds(part, counted)),
        AnyCondition any => any.Conditions.Any(part => Holds(part, counted)),
        FieldCondition comparison => counted.TryGetValue(comparison.FieldId, out var answer) && Holds(comparison, answer),
        _ => throw new UnreachableException(),
    };

    private static bool Holds(FieldCondition comparison, ProcedureAnswer answer) => (comparison, answer) switch
    {
        (AnsweredCondition, _) => true,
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

    private static bool HasContent(ProcedureAnswer answer) => answer switch
    {
        TextAnswer text => !string.IsNullOrWhiteSpace(text.Value),
        ChoiceAnswer choice => !choice.OptionIds.IsDefaultOrEmpty,
        _ => true,
    };

    private static AnswerFault? Check(ProcedureField field, ProcedureAnswer answer) => (field, answer) switch
    {
        (TextField, TextAnswer text) => CheckLength(text, ProcedureLimits.LongestTextAnswer),
        (BarcodeField, TextAnswer text) => CheckLength(text, ProcedureLimits.LongestBarcode),
        (NumberField number, NumberAnswer given) => CheckNumber(number, given.Value),
        (ScoreField score, NumberAnswer given) => CheckScore(score, given.Value),
        (CheckboxField or YesNoField, BooleanAnswer) => null,
        (ChoiceField choice, ChoiceAnswer given) => CheckOptions(choice, given),
        (DateField, DateAnswer) => null,
        (PlaceField, PlaceAnswer place) => CheckPlace(place),
        (MediaField media, FileAnswer file) => CheckFile(media, file),
        _ => AnswerFault.WrongType,
    };

    private static AnswerFault? CheckLength(TextAnswer answer, int longest) =>
        answer.Value.Length > longest ? AnswerFault.TooLong : null;

    private static AnswerFault? CheckNumber(NumberField field, decimal value)
    {
        if (value < field.Minimum || value > field.Maximum)
        {
            return AnswerFault.OutsideLimits;
        }

        return field.FitsPrecision(value) ? null : AnswerFault.TooPrecise;
    }

    private static AnswerFault? CheckScore(ScoreField field, decimal value)
    {
        if (value < field.Minimum || value > field.Maximum)
        {
            return AnswerFault.OutsideLimits;
        }

        return decimal.IsInteger(value) ? null : AnswerFault.TooPrecise;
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
}
