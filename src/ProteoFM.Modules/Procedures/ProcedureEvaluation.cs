using System.Collections.Immutable;

namespace ProteoFM.Modules.Procedures;

/// <summary>Why the answer of a visible field cannot be taken.</summary>
public enum AnswerFault
{
    /// <summary>The field is required and has no answer.</summary>
    Missing,

    /// <summary>The field has more than one answer.</summary>
    Repeated,

    /// <summary>The answer does not fit the type of the field.</summary>
    WrongType,
    TooLong,
    OutsideLimits,

    /// <summary>More digits after the point than the field allows.</summary>
    TooPrecise,
    UnknownOption,

    /// <summary>More than one option of a single choice, or the same option twice.</summary>
    TooManyOptions,
    WrongContentType,
    WrongFileSize,
}

/// <param name="FieldId">The field.</param>
/// <param name="Phase">The part of the work to which it belongs.</param>
/// <param name="IsVisible">A hidden field is never required and has no fault, whatever its answer is.</param>
/// <param name="IsRequired">Whether it needs an answer now.</param>
/// <param name="Fault">What is wrong with the answer, if anything.</param>
public sealed record FieldState(Guid FieldId, ProcedurePhase Phase, bool IsVisible, bool IsRequired, AnswerFault? Fault);

/// <param name="Fields">All fields, in the order of the procedure.</param>
/// <param name="UnknownFieldIds">Fields that have an answer but do not stand in the procedure.</param>
public sealed record ProcedureEvaluation(ImmutableArray<FieldState> Fields, ImmutableArray<Guid> UnknownFieldIds)
{
    /// <summary>The missing and wrong answers of one part of the work.</summary>
    public IEnumerable<FieldState> FaultsIn(ProcedurePhase phase) =>
        Fields.Where(field => field.Phase == phase && field.Fault is not null);
}
