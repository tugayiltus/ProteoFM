using System.Collections.Immutable;

namespace ProteoFM.Modules.Procedures;

/// <summary>What a procedure asks and shows, in the order of its sections. It cannot change; an edit makes another one.</summary>
public sealed record ProcedureDefinition
{
    public required ImmutableArray<ProcedureSection> Sections { get; init; }
}

public sealed record ProcedureSection
{
    /// <summary>Stays the same in all versions.</summary>
    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public required ImmutableArray<ProcedureField> Fields { get; init; }
}
