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

    /// <summary>The text holds U+0000, which PostgreSQL does not store.</summary>
    ForbiddenCharacter,

    /// <summary>Not a value that can be entered. A value outside the expected range is no fault.</summary>
    OutsideLimits,

    /// <summary>More digits after the point than the field allows.</summary>
    TooPrecise,
    UnknownOption,

    /// <summary>More than one option of a single choice, or the same option twice.</summary>
    TooManyOptions,
    WrongContentType,
    WrongFileSize,

    /// <summary>The item failed and asks for a photo then. Only an inspection says so, because it has the photos.</summary>
    PhotoMissing,

    /// <summary>
    /// The person has not confirmed that they looked at the document and the video of the step. Only an inspection says so.
    /// </summary>
    NotReviewed,

    /// <summary>The scan of a file is not finished. Only an inspection says so.</summary>
    FileWaiting,

    /// <summary>The scan refused a file, and somebody has to remove it. Only an inspection says so.</summary>
    FileRefused,
}

/// <param name="FieldId">The field.</param>
/// <param name="Phase">The part of the work to which it belongs.</param>
/// <param name="IsVisible">A hidden field is never required and has no fault, whatever its answer is.</param>
/// <param name="IsRequired">Whether it needs an answer now.</param>
/// <param name="Fault">What is wrong with the answer, if anything.</param>
/// <param name="IsOutsideExpected">Whether a right answer lies outside the expected range of its field.</param>
public sealed record FieldState(
    Guid FieldId, ProcedurePhase Phase, bool IsVisible, bool IsRequired, AnswerFault? Fault, bool IsOutsideExpected = false);

/// <param name="Fields">All fields, in the order of the procedure.</param>
/// <param name="UnknownFieldIds">Fields that have an answer but do not stand in the procedure.</param>
public sealed record ProcedureEvaluation(ImmutableArray<FieldState> Fields, ImmutableArray<Guid> UnknownFieldIds)
{
    /// <summary>The missing and wrong answers of this part of the work alone. Earlier parts can still have faults.</summary>
    public IEnumerable<FieldState> FaultsOnlyIn(ProcedurePhase phase) =>
        Fields.Where(field => field.Phase == phase && field.Fault is not null);

    /// <summary>The missing and wrong answers of this part of the work and of all earlier ones. The hand-over needs this one.</summary>
    public IEnumerable<FieldState> FaultsUpToAndIncluding(ProcedurePhase phase) =>
        Fields.Where(field => field.Phase <= phase && field.Fault is not null);
}
