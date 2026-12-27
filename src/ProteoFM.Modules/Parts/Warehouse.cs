using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Parts;

/// <summary>A store of one facility. It never moves to another one.</summary>
public sealed class Warehouse : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "warehouse";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>A shelf, a drawer or another place inside of one warehouse.</summary>
public sealed class Bin : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "bin";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The facility of the warehouse.</summary>
    public required Guid FacilityId { get; init; }

    public required Guid WarehouseId { get; init; }

    public required string Code { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
