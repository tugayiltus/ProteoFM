using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Content that has to go, because no file has it any more. The row stays until the object store has confirmed it, so a
/// crash or an outage forgets nothing.
/// </summary>
public sealed class FileDeletion : ITenantOwned
{
    public required Guid TenantId { get; init; }

    /// <summary>The file whose objects are deleted. Its record does not exist any more.</summary>
    public required Guid FileId { get; init; }

    public required DateTimeOffset DueAt { get; set; }

    public int Attempts { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }
}
