using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Automation;

/// <summary>What the outbox carries: identifiers, and the state that the work came into.</summary>
/// <param name="VersionIds">The versions that ran at that moment. A rule that is published later does not reach back.</param>
internal sealed record RuleEvent(int Schema, Guid WorkOrderId, WorkOrderStatus Status, IReadOnlyList<Guid> VersionIds);

/// <summary>
/// Notes what a rule waits for, in the transaction of the change. It looks at the records that are about to be saved, so no
/// way to make or change work can forget it. Without a rule for it nothing is written.
/// </summary>
internal static class RuleEvents
{
    public const string RaisedEvent = "automation.raised";
    private const int Schema = 1;

    public static async Task AddAsync(ProteoDbContext context, TenantScope scope, CancellationToken cancellationToken)
    {
        var raised = context.ChangeTracker.Entries<WorkOrder>().Where(row => row.Entity.SampleSetId is null)
            .Select(row => (Work: row.Entity, Trigger: TriggerOf(row, scope.UserId is not null)))
            .Where(row => row.Trigger is not null).ToList();
        if (raised.Count == 0)
        {
            return;
        }

        var triggers = raised.Select(row => row.Trigger!.Value).Distinct().ToArray();
        var versions = await context.AutomationVersions.AsNoTracking()
            .Where(row => triggers.Contains(row.Trigger) && context.AutomationRules.Any(rule =>
                rule.Id == row.RuleId && rule.IsActive && rule.PublishedNumber == row.Number))
            .OrderBy(row => row.RuleId).Select(row => new { row.Id, row.Trigger }).ToListAsync(cancellationToken);
        foreach (var (work, trigger) in raised)
        {
            Guid[] waiting = [.. versions.Where(row => row.Trigger == trigger).Select(row => row.Id)];
            if (waiting.Length > 0)
            {
                Add(context, work, waiting);
            }
        }
    }

    /// <summary>The worker changes states by the clock. Only what a person does starts a rule, so that both never play against each other.</summary>
    private static RuleTrigger? TriggerOf(EntityEntry<WorkOrder> row, bool isPerson) => row.State switch
    {
        EntityState.Added => RuleTrigger.WorkCreated,
        EntityState.Modified when isPerson
            && row.Property(work => work.Status) is { OriginalValue: var before, CurrentValue: var after } && before != after =>
            RuleTrigger.StatusChanged,
        _ => null,
    };

    private static void Add(ProteoDbContext context, WorkOrder work, Guid[] versions)
    {
        var id = Guid.CreateVersion7();
        var now = context.GetService<TimeProvider>().GetUtcNow();
        context.Add(new OutboxMessage
        {
            Id = id,
            TenantId = work.TenantId,
            Type = RaisedEvent,
            Payload = JsonSerializer.Serialize(
                new RuleEvent(Schema, work.Id, work.Status, versions), JsonSerializerOptions.Web),
            DeduplicationKey = $"{RaisedEvent}:{id}",
            CorrelationId = Activity.Current?.TraceId.ToString(),
            OccurredAt = now,
            AvailableAt = now,
        });
    }
}
