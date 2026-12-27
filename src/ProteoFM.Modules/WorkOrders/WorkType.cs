using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>A kind of work. It has either a key of the system or a name of the organization.</summary>
public sealed class WorkType : ITenantOwned
{
    /// <summary>The type that every request starts with.</summary>
    public const string ServiceRequest = "service_request";

    /// <summary>What happened to people. Its texts do not leave the installation without a permission of the organization.</summary>
    public const string SafetyIncident = "safety_incident";

    /// <summary>Every organization has each of them once.</summary>
    public static readonly IReadOnlyList<string> SystemKeys =
    [
        "preventive", "corrective", "predictive", "calibration", "inspection", "compliance", "emergency",
        ServiceRequest, "project_task", "order_task", "general", "downtime", "condition_monitoring",
        SafetyIncident, "periodic",
    ];

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Names a type of the system. The client translates it.</summary>
    public string? Key { get; init; }

    /// <summary>Set exactly when there is no key.</summary>
    public string? Name { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
