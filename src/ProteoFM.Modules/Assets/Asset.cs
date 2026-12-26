using ProteoFM.Modules.Data;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Assets;

public enum Criticality
{
    Low,
    Medium,
    High,
    Critical,
}

public enum OperatingStatus
{
    NotTracked,
    Running,
    Down,
    Faulty,
    InMaintenance,
}

/// <summary>A thing that is looked after. It never leaves its facility.</summary>
public sealed class Asset : ITenantOwned, ISampleMarked
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The building, floor or area. Null means directly in the facility.</summary>
    public Guid? LocationId { get; set; }

    /// <summary>The asset that this one is a part of.</summary>
    public Guid? ParentId { get; set; }

    public Guid CategoryId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Brand { get; set; }

    public string? Model { get; set; }

    public string? SerialNumber { get; set; }

    public Criticality Criticality { get; set; }

    public OperatingStatus OperatingStatus { get; set; }

    /// <summary>A calendar day without a time zone, like the two days of the warranty.</summary>
    public DateOnly? InstalledOn { get; set; }

    public DateOnly? WarrantyStartsOn { get; set; }

    public DateOnly? WarrantyEndsOn { get; set; }

    public Guid? DepartmentId { get; set; }

    public Guid? ResponsibleId { get; set; }

    public Guid? MaintainerId { get; set; }

    public Guid? InspectorId { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    /// <inheritdoc />
    public Guid? SampleSetId { get; init; }

    public int Version { get; set; } = 1;
}
