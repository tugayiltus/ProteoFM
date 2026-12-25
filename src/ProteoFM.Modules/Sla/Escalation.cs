using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Sla;

/// <summary>Work that needs attention, because its time runs out or because a person says so. It never changes.</summary>
public sealed class Escalation : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>Set exactly together with the level. Each level comes once in a period.</summary>
    public Guid? PeriodId { get; init; }

    /// <summary>1 to 3, or empty when a person escalated.</summary>
    public int? Level { get; init; }

    public required List<EscalationRecipient> Recipients { get; init; }

    /// <summary>Set exactly when a person escalated.</summary>
    public string? Reason { get; init; }

    public Guid? ActorUserId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
