using System.Diagnostics;
using System.Text.Json;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Platform;

/// <summary>Adds audit and outbox rows to the running transaction, so that they exist exactly when the change does.</summary>
public sealed class EventRecorder(ProteoDbContext context, TenantContext tenant, TimeProvider clock)
{
    private Guid TenantId => tenant.Current?.TenantId
        ?? throw new InvalidOperationException("Events are recorded inside a tenant session.");

    private static string? CorrelationId => Activity.Current?.TraceId.ToString();

    /// <param name="action">What happened, for example <c>profile.updated</c>.</param>
    /// <param name="subjectType">The kind of record it happened to.</param>
    /// <param name="subjectId">The record it happened to.</param>
    /// <param name="actorUserId">Who did it, or null for the system or an unknown caller.</param>
    /// <param name="details">Names and identifiers only. Audit rows outlive the personal data they refer to.</param>
    public void Audit(string action, string subjectType, Guid subjectId, Guid? actorUserId, object? details = null) =>
        context.Add(new AuditEvent
        {
            Id = Guid.CreateVersion7(),
            TenantId = TenantId,
            ActorUserId = actorUserId,
            Action = action,
            SubjectType = subjectType,
            SubjectId = subjectId,
            Details = JsonSerializer.Serialize(details ?? new { }, JsonSerializerOptions.Web),
            CorrelationId = CorrelationId,
            OccurredAt = clock.GetUtcNow(),
        });

    /// <param name="type">The event type that consumers subscribe to.</param>
    /// <param name="deduplicationKey">Identifies the change. A second event with this key fails the transaction.</param>
    /// <param name="payload">Identifiers and a schema version. Consumers read the current state themselves.</param>
    public void Publish(string type, string deduplicationKey, object payload)
    {
        var now = clock.GetUtcNow();
        context.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TenantId = TenantId,
            Type = type,
            Payload = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web),
            DeduplicationKey = deduplicationKey,
            CorrelationId = CorrelationId,
            OccurredAt = now,
            AvailableAt = now,
        });
    }
}
