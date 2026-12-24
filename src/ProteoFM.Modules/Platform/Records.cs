using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Platform;

/// <summary>An append-only record of who changed what.</summary>
public sealed class AuditEvent : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public Guid? ActorUserId { get; init; }

    public required string Action { get; init; }

    public required string SubjectType { get; init; }

    public required Guid SubjectId { get; init; }

    public string Details { get; init; } = "{}";

    public string? CorrelationId { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}

/// <summary>A completed write request, kept so that a repeat is refused.</summary>
public sealed class IdempotencyRecord : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required string Operation { get; init; }

    public required string Key { get; init; }

    public required byte[] RequestHash { get; init; }

    public required string Location { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>An event saved in the same transaction as the change that caused it.</summary>
public sealed class OutboxMessage : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Type { get; init; }

    public required string Payload { get; init; }

    public required string DeduplicationKey { get; init; }

    public string? CorrelationId { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required DateTimeOffset AvailableAt { get; set; }

    public int Attempts { get; set; }

    public Guid? LeaseId { get; set; }

    public DateTimeOffset? LeasedUntil { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }

    public DateTimeOffset? DeadLetteredAt { get; set; }

    public string? LastError { get; set; }
}

/// <summary>Proof that a consumer handled an event. Its key makes a second delivery harmless.</summary>
public sealed class OutboxDelivery : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid MessageId { get; init; }

    public required string Consumer { get; init; }

    public required DateTimeOffset DeliveredAt { get; init; }
}
