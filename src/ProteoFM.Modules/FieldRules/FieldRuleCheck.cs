using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

public enum FieldRuleFaultKind
{
    /// <summary>Two conditions have the same id.</summary>
    DuplicateId,

    /// <summary>The same stage asks for the same thing twice.</summary>
    Twice,

    /// <summary>This kind cannot be met at this stage.</summary>
    WrongStage,

    MissingField,

    /// <summary>This kind does not use the field.</summary>
    UnusedField,

    /// <summary>The value is out of its range.</summary>
    WrongValue,

    /// <summary>The team, department or person does not exist or is not active.</summary>
    UnknownTarget,

    /// <summary>The category asks for the same evidence with another standard.</summary>
    CategoryConflict,
}

/// <summary>Why a draft cannot be published.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="ConditionId">In which condition.</param>
/// <param name="Field">The field of the condition, when one is to blame.</param>
/// <param name="CategoryId">The category that contradicts the condition.</param>
/// <param name="CategoryName">The name of that category.</param>
public sealed record FieldRuleFault(
    FieldRuleFaultKind Kind, Guid ConditionId, string? Field = null, Guid? CategoryId = null, string? CategoryName = null);

/// <summary>Finds the faults of conditions that need no look into the database.</summary>
public static class FieldRuleCheck
{
    public const int LeastRadius = 10;
    public const int LargestRadius = 100_000;
    public const int LongestKeepDays = 365;

    private static readonly FieldStage[] InTheField = [FieldStage.Start, FieldStage.Step, FieldStage.HandIn];
    private static readonly FieldStage[] Everywhere = [FieldStage.Create, .. InTheField];
    private static readonly FieldStage[] AtTheEnd = [FieldStage.HandIn];

    private static readonly Dictionary<FieldConditionKind, Shape> Shapes = new()
    {
        [FieldConditionKind.AllowedGroups] = new(Everywhere, [], ["teamIds", "departmentIds"]),
        [FieldConditionKind.AuthorizedPerson] = new(Everywhere, ["memberId"], []),
        [FieldConditionKind.Place] = new(Everywhere, ["target", "radiusMeters", "keepDays"], []),
        [FieldConditionKind.DocumentRead] = new(Everywhere, ["subject"], []),
        [FieldConditionKind.VideoWatched] = new(Everywhere, ["subject"], []),
        [FieldConditionKind.LivePicture] = new(InTheField, [], []),
        [FieldConditionKind.Evidence] = new(InTheField, [], []),
        [FieldConditionKind.SoundRecording] = new(InTheField, [], []),
        [FieldConditionKind.ReporterSignature] = new(AtTheEnd, [], []),
        [FieldConditionKind.FinalMeasurement] = new(AtTheEnd, ["quantity", "unit"], ["subject", "least", "most"]),
        [FieldConditionKind.SolutionNote] = new(AtTheEnd, ["leastCharacters"], []),
    };

    public static List<FieldRuleFault> FaultsOf(IReadOnlyList<FieldCondition> conditions)
    {
        var faults = conditions.GroupBy(condition => condition.Id).Where(same => same.Skip(1).Any())
            .Select(same => new FieldRuleFault(FieldRuleFaultKind.DuplicateId, same.Key)).ToList();
        faults.AddRange(conditions
            .GroupBy(condition => (condition.Stage, condition.Kind, condition.Quantity, Subject: condition.Subject?.Trim()))
            .SelectMany(same => same.Skip(1))
            .Select(condition => new FieldRuleFault(FieldRuleFaultKind.Twice, condition.Id)));
        foreach (var condition in conditions)
        {
            faults.AddRange(FaultsOf(condition));
        }

        return faults;
    }

    private static IEnumerable<FieldRuleFault> FaultsOf(FieldCondition condition)
    {
        var shape = Shapes[condition.Kind];
        if (!shape.Stages.Contains(condition.Stage))
        {
            yield return new(FieldRuleFaultKind.WrongStage, condition.Id);
        }

        var given = FieldsOf(condition);
        foreach (var field in shape.Required.Except(given))
        {
            yield return new(FieldRuleFaultKind.MissingField, condition.Id, field);
        }

        foreach (var field in given.Except(shape.Required).Except(shape.Optional))
        {
            yield return new(FieldRuleFaultKind.UnusedField, condition.Id, field);
        }

        if (condition.Kind == FieldConditionKind.AllowedGroups && given.Count == 0)
        {
            yield return new(FieldRuleFaultKind.MissingField, condition.Id, "teamIds");
        }

        foreach (var field in WrongValuesOf(condition))
        {
            yield return new(FieldRuleFaultKind.WrongValue, condition.Id, field);
        }
    }

    private static IEnumerable<string> WrongValuesOf(FieldCondition condition)
    {
        if (condition.RadiusMeters is < LeastRadius or > LargestRadius)
        {
            yield return "radiusMeters";
        }

        if (condition.KeepDays is < 1 or > LongestKeepDays)
        {
            yield return "keepDays";
        }

        if (condition.LeastCharacters is < 1 or > Lengths.Description)
        {
            yield return "leastCharacters";
        }

        if (condition is { Quantity: { } quantity, Unit: { } unit } && !MeasuredUnits.Fits(quantity, unit))
        {
            yield return "unit";
        }

        if (condition.Least > condition.Most)
        {
            yield return "most";
        }
    }

    private static List<string> FieldsOf(FieldCondition condition)
    {
        (string Name, bool IsGiven)[] fields =
        [
            ("teamIds", condition.TeamIds is { Count: > 0 }),
            ("departmentIds", condition.DepartmentIds is { Count: > 0 }),
            ("memberId", condition.MemberId is not null),
            ("target", condition.Target is not null),
            ("radiusMeters", condition.RadiusMeters is not null),
            ("keepDays", condition.KeepDays is not null),
            ("subject", !string.IsNullOrWhiteSpace(condition.Subject)),
            ("quantity", condition.Quantity is not null),
            ("unit", condition.Unit is not null),
            ("least", condition.Least is not null),
            ("most", condition.Most is not null),
            ("leastCharacters", condition.LeastCharacters is not null),
        ];
        return [.. fields.Where(field => field.IsGiven).Select(field => field.Name)];
    }

    private sealed record Shape(FieldStage[] Stages, string[] Required, string[] Optional);
}
