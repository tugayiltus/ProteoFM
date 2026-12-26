namespace ProteoFM.Modules.Procedures;

/// <summary>Why a definition cannot be published.</summary>
public enum ProcedureFaultKind
{
    NoFields,
    TooManySections,
    TooManyFields,
    TooManyOptions,

    /// <summary>The whole definition is longer than <see cref="ProcedureLimits.LongestDefinition"/>.</summary>
    TooLarge,

    /// <summary>A section, a field, an option or the file of a picture has an empty id.</summary>
    NoId,

    /// <summary>Two sections, two fields or two options of one field have the same id.</summary>
    RepeatedId,

    /// <summary>A title, a label or a unit is empty.</summary>
    NoText,
    TextTooLong,
    UnknownPhase,
    NoOptions,
    WrongPrecision,

    /// <summary>The lower limit is above the upper one, or a limit has more digits than the field allows.</summary>
    WrongLimits,
    NoContentTypes,

    /// <summary>Not written as a kind of file, not fit for the field, or too many of them.</summary>
    WrongContentTypes,
    WrongFileSize,

    /// <summary>A picture that explains the work takes no answer, so it cannot be required.</summary>
    RequiredInstruction,
    ConditionTooDeep,
    ConditionTooLarge,

    /// <summary>A group without conditions.</summary>
    EmptyCondition,
    ConditionOnUnknownField,

    /// <summary>The condition refers to its own field or to one that comes later in the order.</summary>
    ConditionOnLaterField,

    /// <summary>The condition refers to a field that is only filled in during a later part of the work.</summary>
    ConditionOnLaterPhase,

    /// <summary>The field depends on itself, directly or over other fields.</summary>
    ConditionLoop,
    ConditionOnUnknownOption,

    /// <summary>The comparison does not fit the type of the field.</summary>
    ConditionDoesNotFit,
}

/// <param name="Kind">What is wrong.</param>
/// <param name="FieldId">The field with the fault. Empty when it belongs to a section or to the whole definition.</param>
/// <param name="SectionId">The section with the fault. Empty when it belongs to a field or to the whole definition.</param>
public sealed record ProcedureFault(ProcedureFaultKind Kind, Guid? FieldId = null, Guid? SectionId = null);
