using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Files;

/// <summary>What a file belongs to. It decides who may see it.</summary>
public enum FilePurpose
{
    Asset,
    Logo,
    Request,
    Work,
}

/// <summary>Describes a file. Its content is in the object store.</summary>
public sealed class StoredFile : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required FilePurpose Purpose { get; init; }

    /// <summary>Set exactly when the purpose is an asset.</summary>
    public Guid? AssetId { get; init; }

    /// <summary>Set exactly when the purpose is a request or work.</summary>
    public Guid? WorkOrderId { get; init; }

    public required string Name { get; init; }

    public required string ContentType { get; init; }

    /// <summary>The bytes that are stored, which are not those that were sent when the file is an image.</summary>
    public required long Size { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
