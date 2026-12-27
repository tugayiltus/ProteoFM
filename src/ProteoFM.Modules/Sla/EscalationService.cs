using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Sla;

/// <param name="FacilityId">Empty for every facility that has no rules of its own.</param>
/// <param name="Levels">One to three, with rising percentages.</param>
public sealed record NewEscalationRuleSet(Guid? FacilityId, IReadOnlyList<EscalationLevel> Levels);

public sealed record EscalationRuleSetChange(
    [property: JsonRequired] int Version, IReadOnlyList<EscalationLevel> Levels);

/// <param name="FacilityId">Empty for every facility that has no rules of its own.</param>
/// <param name="Levels">In rising order. The first one is level 1.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record EscalationRuleSetItem(
    Guid Id, Guid? FacilityId, IReadOnlyList<EscalationLevel> Levels, int Version);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Reason">Why the work cannot wait.</param>
public sealed record WorkOrderEscalation([property: JsonRequired] int Version, string Reason);

/// <summary>Keeps the rules for escalations, and lets a planner escalate by hand.</summary>
public sealed class EscalationService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    WorkOrderService workOrders, Notifier notifier, TimeProvider clock)
{
    private const string Subject = "escalation_rule_set";
    private const int MostLevels = 3;
    private const int MostPercent = 1000;

    public Task<Page<EscalationRuleSetItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageSla, async (_, token) =>
        {
            var rows = context.EscalationRuleSets.AsNoTracking();
            var found = await rows.OrderBy(row => row.FacilityId != null).ThenBy(row => row.FacilityId)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<EscalationRuleSetItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<EscalationRuleSetItem> CreateAsync(
        ActiveSession active, NewEscalationRuleSet request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Levels);
        return WriteAsync(active, key, collection, "escalation_rule_set.exists", async token =>
        {
            if (request.FacilityId is { } facility
                && !await context.Facilities.AnyAsync(row => row.Id == facility && row.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("facilityId");
            }

            await RequireTargetsAsync(request.Levels, request.FacilityId, token);
            var rules = new EscalationRuleSet
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                Levels = Cleaned(request.Levels),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(rules);
            events.Audit("escalation_rule_set.created", Subject, rules.Id, active.UserId);
            return rules;
        }, cancellationToken);
    }

    /// <summary>Work that begins from now on follows the new levels.</summary>
    public Task<EscalationRuleSetItem> UpdateAsync(
        ActiveSession active, Guid id, EscalationRuleSetChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Levels);
        return WriteAsync(active, key, collection, "version.conflict", async token =>
        {
            var rules = await FindAsync(id, change.Version, token);
            await RequireTargetsAsync(change.Levels, rules.FacilityId, token);
            rules.Levels = Cleaned(change.Levels);
            rules.Version++;
            events.Audit("escalation_rule_set.changed", Subject, id, active.UserId);
            return rules;
        }, cancellationToken);
    }

    public Task DeleteAsync(ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageSla, async token =>
        {
            context.Remove(await FindAsync(id, version, token));
            events.Audit("escalation_rule_set.deleted", Subject, id, active.UserId);
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }

    /// <summary>Goes to everybody who plans or administers at the facility, whatever the rules say.</summary>
    public Task<WorkOrderDetails> EscalateAsync(
        ActiveSession active, Guid id, WorkOrderEscalation escalation, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(escalation);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", escalation.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return workOrders.ChangeAsync(
            active, id, escalation.Version, WorkOrderAction.Escalate, key, location, async (row, token) =>
            {
                var raised = new Escalation
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = row.TenantId,
                    WorkOrderId = row.Id,
                    Recipients =
                        [EscalationRecipient.Planner, EscalationRecipient.FacilityAdmin, EscalationRecipient.OrgAdmin],
                    Reason = escalation.Reason.Trim(),
                    ActorUserId = active.UserId,
                    CreatedAt = clock.GetUtcNow(),
                };
                context.Add(raised);
                await notifier.NotifyEscalationAsync(row, raised, token);
                events.Audit("work_order.escalated", WorkOrder.Subject, id, active.UserId);
            }, cancellationToken);
    }

    private static EscalationRuleSetItem Describe(EscalationRuleSet row) =>
        new(row.Id, row.FacilityId, row.Levels, row.Version);

    private static List<EscalationLevel> Cleaned(IEnumerable<EscalationLevel> levels) =>
        [.. levels.Select(level => level with { Recipients = [.. level.Recipients.Distinct().Order()] })];

    private static void Validate(IReadOnlyList<EscalationLevel>? levels)
    {
        var errors = new Dictionary<string, string[]>();
        if (levels is not { Count: > 0 and <= MostLevels }
            || levels.Any(level => level is not { Percent: > 0 and <= MostPercent })
            || levels.Zip(levels.Skip(1)).Any(pair => pair.First.Percent >= pair.Second.Percent))
        {
            errors["levels"] = ["escalation_rule_set.wrong_levels"];
        }
        else if (levels.Any(level => level.Recipients is not { Count: > 0 } || !level.Recipients.All(Enum.IsDefined)))
        {
            errors["levels"] = ["escalation_rule_set.no_recipients"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>
    /// The targets have to be able to do work at the facility, or somewhere when the rules are for all of them. The
    /// worker asks again when the time has come.
    /// </summary>
    private async Task RequireTargetsAsync(
        IReadOnlyList<EscalationLevel> levels, Guid? facilityId, CancellationToken cancellationToken)
    {
        foreach (var target in levels.Select(level => level.Handover).OfType<EscalationTarget>().Distinct())
        {
            var isKnown = target switch
            {
                { TeamId: { } team, AssigneeId: null } => await context.Teams.AnyAsync(
                    row => row.Id == team && row.IsActive && (facilityId == null || row.FacilityId == facilityId),
                    cancellationToken),
                { TeamId: null, AssigneeId: { } person } => await context.Memberships.AnyAsync(
                    row => row.Id == person && row.IsActive && context.RoleAssignments.Any(grant =>
                        grant.MembershipId == row.Id && grant.Role == Role.Technician
                        && (facilityId == null || grant.FacilityId == null || grant.FacilityId == facilityId)),
                    cancellationToken),
                _ => false,
            };
            if (!isKnown)
            {
                throw WorkOrderRefusals.WrongTarget("levels");
            }
        }
    }

    private Task<EscalationRuleSetItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, string conflict,
        Func<CancellationToken, Task<EscalationRuleSet>> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageSla, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var rules = await change(token);
            idempotency.Complete(key, $"{collection}/{rules.Id}");
            await context.SaveOrRejectAsync(conflict, token);
            return Describe(rules);
        }, cancellationToken);

    private async Task<EscalationRuleSet> FindAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var rules = await context.EscalationRuleSets.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return rules.Version == version
            ? rules
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
