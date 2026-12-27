using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>What the assistant does with work that has no person.</summary>
public enum AssignmentMode
{
    /// <summary>Nothing.</summary>
    Off,

    /// <summary>It names a person and a time, and changes nothing.</summary>
    Proposal,

    /// <summary>It gives out the work and books it.</summary>
    Automatic,
}

/// <summary>The choice of one site. A site without a record is off.</summary>
public sealed class AssignmentPolicy : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required AssignmentMode Mode { get; set; }

    /// <summary>When the worker looks at the open work of the site again.</summary>
    public required DateTimeOffset NextRunAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>Why work has no person after the assistant has looked at it. The record goes when somebody has the work.</summary>
public sealed class AssignmentCheck : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>One of the codes in <see cref="ScheduleRefusals"/>.</summary>
    public required string Code { get; set; }

    public required DateTimeOffset CheckedAt { get; set; }
}
