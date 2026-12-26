using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// Says that a procedure has a file, so that its draft can use it. A copy of a procedure has the same files with rows of its
/// own. The file stays as long as one procedure has it.
/// </summary>
public sealed class ProcedureFile : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ProcedureId { get; init; }

    public required Guid FileId { get; init; }
}

/// <summary>
/// Says that a published version uses a file of its procedure. The database gives nobody the right to change or delete it,
/// and lets the file not go while it is there.
/// </summary>
public sealed class PublishedProcedureFile : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VersionId { get; init; }

    public required Guid ProcedureId { get; init; }

    public required Guid FileId { get; init; }
}
