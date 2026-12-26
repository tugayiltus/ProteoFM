using ProteoFM.Modules.Data;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Locations;

public enum LocationKind
{
    Facility,
    Building,
    Floor,
    Area,
}

/// <summary>A building, floor or area. The root of its tree is a facility and never changes.</summary>
public sealed class Location : ITenantOwned, ISampleMarked
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The building, floor or area above. Null means directly below the facility.</summary>
    public Guid? ParentId { get; set; }

    public required LocationKind Kind { get; init; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    /// <inheritdoc />
    public Guid? SampleSetId { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>One row for every facility, building, floor and area. It comes from a view and is read only.</summary>
public sealed class LocationNode : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The own identifier for a facility.</summary>
    public required Guid FacilityId { get; init; }

    /// <summary>Null for a facility only.</summary>
    public Guid? ParentId { get; init; }

    public required LocationKind Kind { get; init; }

    public required string Code { get; init; }

    public required string Name { get; init; }

    /// <summary>Set for a facility only.</summary>
    public string? TimeZone { get; init; }

    public required bool IsActive { get; init; }

    public required int Version { get; init; }
}
