using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>A named area of the organization, made of sites and of locations inside them (ADR-0061).</summary>
public sealed class ServiceZone : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    /// <summary>A zone out of use limits nobody.</summary>
    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>A place that belongs to a zone. A location brings everything below it along.</summary>
public sealed class ServiceZonePlace : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ServiceZoneId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>Empty: the whole site.</summary>
    public required Guid? LocationId { get; init; }
}

/// <summary>A person who serves a zone.</summary>
public sealed class ServiceZoneMember : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ServiceZoneId { get; init; }

    public required Guid MembershipId { get; init; }
}
