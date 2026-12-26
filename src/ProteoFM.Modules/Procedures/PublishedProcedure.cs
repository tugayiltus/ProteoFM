using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Procedures;

/// <summary>The stored form of a <see cref="ProcedureVersion"/>. The database gives nobody the right to change or delete it.</summary>
public sealed class PublishedProcedure : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ProcedureId { get; init; }

    /// <summary>1, 2, 3 and so on for one procedure.</summary>
    public required int Number { get; init; }

    /// <summary>The title at the moment of publishing.</summary>
    public required string Title { get; init; }

    /// <summary>The description at the moment of publishing.</summary>
    public required string Description { get; init; }

    /// <summary>The form of <see cref="ProcedureJson"/>, without faults.</summary>
    public required string Definition { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }
}
