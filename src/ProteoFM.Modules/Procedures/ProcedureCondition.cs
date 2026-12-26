using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// A rule over the answers of earlier fields. A comparison with a field that is hidden, or that has no right answer, never
/// holds.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(AllCondition), "all")]
[JsonDerivedType(typeof(AnyCondition), "any")]
[JsonDerivedType(typeof(AnsweredCondition), "answered")]
[JsonDerivedType(typeof(BooleanCondition), "boolean")]
[JsonDerivedType(typeof(OptionCondition), "option")]
[JsonDerivedType(typeof(NumberCondition), "number")]
[JsonDerivedType(typeof(OutsideExpectedCondition), "outsideExpected")]
public abstract record ProcedureCondition
{
    private protected ProcedureCondition()
    {
    }
}

public abstract record ConditionGroup : ProcedureCondition
{
    private protected ConditionGroup()
    {
    }

    public required ImmutableArray<ProcedureCondition> Conditions { get; init; }
}

public sealed record AllCondition : ConditionGroup;

public sealed record AnyCondition : ConditionGroup;

/// <summary>A comparison with the answer of one field.</summary>
public abstract record FieldCondition : ProcedureCondition
{
    private protected FieldCondition()
    {
    }

    public required Guid FieldId { get; init; }
}

/// <summary>Holds for any right answer, also for a clear "no".</summary>
public sealed record AnsweredCondition : FieldCondition;

/// <summary>For a checkbox and for yes/no. No answer is neither of the two values.</summary>
public sealed record BooleanCondition : FieldCondition
{
    public required bool Value { get; init; }
}

/// <summary>Holds while the option is chosen, alone or among others.</summary>
public sealed record OptionCondition : FieldCondition
{
    public required Guid OptionId { get; init; }
}

public enum NumberComparison
{
    Equal,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
}

/// <summary>For a number and for a score. The answer stands on the left of the comparison.</summary>
public sealed record NumberCondition : FieldCondition
{
    public required NumberComparison Comparison { get; init; }

    public required decimal Value { get; init; }
}

/// <summary>For a number and for a score with an expected range. Holds for a right answer that lies outside that range.</summary>
public sealed record OutsideExpectedCondition : FieldCondition;
