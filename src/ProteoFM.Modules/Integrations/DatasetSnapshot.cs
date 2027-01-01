using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// What a dataset held at one moment for one connection. Every page of a reading comes from it, so the pages fit together and
/// their sum is the total, however much changes in the meantime.
/// </summary>
public sealed class DatasetSnapshot : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ConnectorId { get; init; }

    public required string DatasetId { get; init; }

    /// <summary>A <see cref="DatasetContent"/> as JSON.</summary>
    public required string Content { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
