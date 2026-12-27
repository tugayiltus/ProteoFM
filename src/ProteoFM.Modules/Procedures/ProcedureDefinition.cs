using System.Collections.Immutable;

namespace ProteoFM.Modules.Procedures;

/// <summary>What a procedure asks and shows, in the order of its sections. It cannot change; an edit makes another one.</summary>
public sealed record ProcedureDefinition
{
    public required ImmutableArray<ProcedureSection> Sections { get; init; }

    /// <summary>
    /// The procedure of the control that somebody else makes after work with this version was finished. Empty: none is asked for.
    /// </summary>
    public Guid? LastControlProcedureId { get; init; }
}

public sealed record ProcedureSection
{
    /// <summary>Stays the same in all versions.</summary>
    public required Guid Id { get; init; }

    public required string Title { get; init; }

    /// <summary>The code of the section on a printed form, as it stands there.</summary>
    public string? Code { get; init; }

    /// <summary>The number of the section on a printed form, as it stands there, for example "3.1". It does not set the order.</summary>
    public string? Number { get; init; }

    public required ImmutableArray<ProcedureField> Fields { get; init; }
}
