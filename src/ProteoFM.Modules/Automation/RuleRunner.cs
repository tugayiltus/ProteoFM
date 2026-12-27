using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Automation;

/// <summary>
/// Runs the rules that wait for an event. Each version runs once for it, whatever happens to the delivery: the run is stored
/// with what the action changed, and the database takes no second one.
/// </summary>
public sealed class RuleRunner(ProteoDbContext context, TenantContext tenant, RuleEngine engine, TimeProvider clock)
    : IOutboxConsumer
{
    public string Name => "workflow-rule";

    public string EventType => RuleEvents.RaisedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var raised = JsonSerializer.Deserialize<RuleEvent>(message.Payload, JsonSerializerOptions.Web)!;
        await context.LockWorkOrderAsync(raised.WorkOrderId, cancellationToken);
        var work = await context.WorkOrders.SingleAsync(row => row.Id == raised.WorkOrderId, cancellationToken);

        // What a rule does starts no other rule, so that two rules cannot keep each other going.
        tenant.IsRuleActing = true;
        try
        {
            foreach (var id in raised.VersionIds)
            {
                await RunAsync(message.Id, id, work, raised.Status, cancellationToken);
            }
        }
        finally
        {
            tenant.IsRuleActing = false;
        }
    }

    private async Task RunAsync(
        Guid eventId, Guid versionId, WorkOrder work, WorkOrderStatus status, CancellationToken cancellationToken)
    {
        if (await context.RuleRuns.AnyAsync(row => row.VersionId == versionId && row.EventId == eventId, cancellationToken))
        {
            return;
        }

        var version = await context.AutomationVersions.AsNoTracking()
            .SingleAsync(row => row.Id == versionId, cancellationToken);
        var rule = RuleJson.Read(version.Definition);
        if (!RuleEngine.Fits(rule.Condition, work, status))
        {
            return;
        }

        var isInForce = await context.AutomationRules.AnyAsync(
            row => row.Id == version.RuleId && row.IsActive && row.PublishedNumber == version.Number, cancellationToken);
        var refusal = isInForce
            ? await engine.FindRefusalAsync(work, rule.Action, version.PublishedBy, cancellationToken)
            : "automation.not_in_force";
        var id = Guid.CreateVersion7();
        var made = refusal is null
            ? await engine.ActAsync(work, rule.Action, version, id, cancellationToken)
            : null;
        context.Add(new RuleRun
        {
            Id = id,
            TenantId = version.TenantId,
            VersionId = versionId,
            EventId = eventId,
            WorkOrderId = work.Id,
            Outcome = refusal is null ? RuleOutcome.Done : RuleOutcome.Refused,
            Code = refusal,
            MadeWorkOrderId = made,
            CreatedAt = clock.GetUtcNow(),
        });
        await context.SaveChangesAsync(cancellationToken);
    }
}
