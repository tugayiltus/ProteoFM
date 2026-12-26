using ProteoFM.Modules.Data;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Organizations;

/// <summary>A site of an organization and the root of its location tree.</summary>
public sealed class Facility : ITenantOwned, ISampleMarked
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public string TimeZone { get; set; } = "UTC";

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    /// <inheritdoc />
    public Guid? SampleSetId { get; init; }

    public int Version { get; set; } = 1;
}
