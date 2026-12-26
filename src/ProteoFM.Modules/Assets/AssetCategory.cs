using ProteoFM.Modules.Data;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Assets;

/// <summary>A kind of asset, such as pumps. It says which attributes its assets have.</summary>
public sealed class AssetCategory : ITenantOwned, ISampleMarked
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    /// <inheritdoc />
    public Guid? SampleSetId { get; init; }

    public int Version { get; set; } = 1;
}
