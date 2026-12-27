namespace ProteoFM.Modules.Procedures;

/// <summary>Why a definition cannot be published.</summary>
public enum ProcedureFaultKind
{
    NoFields,
    TooManySections,
    TooManyFields,
    TooManyOptions,

    /// <summary>
    /// The whole definition is longer than <see cref="ProcedureLimits.LongestDefinition"/>. Counts for saving and publishing only.
    /// </summary>
    TooLarge,

    /// <summary>A list was never set or has a gap, or a text that has to be there is not even empty.</summary>
    NoValue,

    /// <summary>A section, a field, an option, or something that a field refers to has an empty id.</summary>
    NoId,

    /// <summary>Two sections, two fields or two options of one field have the same id.</summary>
    RepeatedId,

    /// <summary>A title, a label or a unit is empty.</summary>
    NoText,
    TextTooLong,

    /// <summary>The text holds U+0000, which PostgreSQL does not store.</summary>
    ForbiddenCharacter,
    UnknownPhase,

    /// <summary>Both a person and a role are responsible.</summary>
    TwoResponsible,
    UnknownRole,

    /// <summary>Not a complete address with https, or one with a name or password, a space or an invisible character in it.</summary>
    WrongAddress,
    NoOptions,
    WrongPrecision,

    /// <summary>The lower limit is above the upper one, or a limit has more digits than the field allows.</summary>
    WrongLimits,

    /// <summary>The expected range is not inside the limits, is upside down, or has more digits than the field allows.</summary>
    WrongExpectedRange,
    NoContentTypes,

    /// <summary>Not written as a kind of file, not fit for the field, or too many of them.</summary>
    WrongContentTypes,

    /// <summary>The storage does not take this kind of file, so nobody could answer. Counts for publishing only.</summary>
    ContentTypeNotStored,

    /// <summary>The procedure has no such file, also when another procedure has it. Counts for publishing only.</summary>
    FileNotStored,

    /// <summary>A picture is no image, a document is no PDF, or a video is none. Counts for publishing only.</summary>
    WrongFileKind,

    /// <summary>The file was not checked yet, or the check did not pass it. Counts for publishing only.</summary>
    FileNotClean,

    /// <summary>The responsible person is no active member. Counts for publishing only.</summary>
    UnknownPerson,

    /// <summary>There is no such asset in use. Counts for publishing only.</summary>
    UnknownAsset,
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
    UnknownComparison,

    /// <summary>No allowed answer of the other field can fulfil the comparison.</summary>
    ConditionNeverHolds,

    /// <summary>A mark for an answer stands at a field that takes no such answer.</summary>
    MisplacedMark,

    /// <summary>A weight lies outside 1 to <see cref="ProcedureLimits.LargestWeight"/>.</summary>
    WrongWeight,

    /// <summary>The procedure of the last control is not published or not in use. Counts for publishing only.</summary>
    UnknownLastControl,
}

/// <param name="Kind">What is wrong.</param>
/// <param name="FieldId">The field with the fault. Empty when it belongs to a section or to the whole definition.</param>
/// <param name="SectionId">The section with the fault. Empty when it belongs to a field or to the whole definition.</param>
public sealed record ProcedureFault(ProcedureFaultKind Kind, Guid? FieldId = null, Guid? SectionId = null);
