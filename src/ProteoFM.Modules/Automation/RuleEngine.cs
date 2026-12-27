using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Trials;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Automation;

/// <summary>
/// Says whether a rule fits work, whether its action is allowed, and carries it out. The trial of a rule asks the same
/// questions and stops before the last step.
/// </summary>
public sealed class RuleEngine(
    ProteoDbContext context, WorkOrderReader reader, AssignmentRules assignments, ScheduledWork works, SlaClock slaClock,
    BookingKeeper bookings, Notifier notifier, EventRecorder events, TrialGate gate, TimeProvider clock)
{
    private const string WrongStatus = "work_order.wrong_status";
    private const string WrongTarget = "work_order.wrong_target";

    /// <param name="status">The state that the event tells about. The work can be further by now.</param>
    internal static bool Fits(RuleCondition condition, WorkOrder work, WorkOrderStatus status) =>
        (condition.FacilityId is null || condition.FacilityId == work.FacilityId)
        && (condition.WorkTypeId is null || condition.WorkTypeId == work.WorkTypeId)
        && (condition.CategoryId is null || condition.CategoryId == work.CategoryId)
        && (condition.Priority is null || condition.Priority == work.Priority)
        && (condition.Status is null || condition.Status == status)
        && (condition.IsRequest is null || condition.IsRequest == work.IsRequest);

    /// <summary>
    /// Asks what a person would be asked. The rule has the rights that its publisher has at this moment, so it ends with
    /// them.
    /// </summary>
    /// <returns>The code of the refusal, or null when the action can be carried out.</returns>
    internal async Task<string?> FindRefusalAsync(
        WorkOrder work, RuleAction action, Guid publisherId, CancellationToken cancellationToken)
    {
        if (!await gate.MayWriteAsync(cancellationToken))
        {
            return "trial.ended";
        }

        var grants = await context.ReadGrantsAsync(publisherId, cancellationToken);
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId)
            || !await reader.VisibleOrNone(grants, publisherId).AnyAsync(row => row.Id == work.Id, cancellationToken))
        {
            return "automation.publisher";
        }

        return action switch
        {
            { Kind: RuleActionKind.Assign, Target: { } target } =>
                await FindAssignRefusalAsync(work, target, cancellationToken),
            { Kind: RuleActionKind.Notify, Recipients: { } recipients } =>
                (await notifier.RecipientsOfAsync(work, recipients, cancellationToken)).Count == 0
                    ? "automation.nobody"
                    : null,
            { Kind: RuleActionKind.FollowUp, FollowUp: { } followUp } =>
                await FindFollowUpRefusalAsync(work, followUp, publisherId, cancellationToken),
            _ => throw Incomplete(),
        };
    }

    /// <summary>Comes after <see cref="FindRefusalAsync"/>, in the same transaction and with the work locked.</summary>
    /// <returns>The new work, when there is one.</returns>
    internal async Task<Guid?> ActAsync(
        WorkOrder work, RuleAction action, AutomationVersion version, Guid runId, CancellationToken cancellationToken)
    {
        switch (action)
        {
            case { Kind: RuleActionKind.Assign, Target: { } target }:
                if (!await slaClock.HandOverAsync(work, target, cancellationToken))
                {
                    throw new InvalidOperationException("The work was not handed over although nothing stood against it.");
                }

                await slaClock.FollowAsync(work, cancellationToken);
                await bookings.FollowAsync(work, cancellationToken);
                return null;
            case { Kind: RuleActionKind.Notify, Recipients: { } recipients }:
                var users = await notifier.RecipientsOfAsync(work, recipients, cancellationToken);
                notifier.Notify(
                    work, $"rule:{runId}", actorUserId: null,
                    users.Select(user => new NotificationTarget(user, NotificationKind.RuleNotice)));
                return null;
            case { Kind: RuleActionKind.FollowUp, FollowUp: { } followUp }:
                return await FollowUpAsync(work, followUp, version, cancellationToken);
            default:
                throw Incomplete();
        }
    }

    private static InvalidOperationException Incomplete() => new("The stored rule has no complete action.");

    private static Assignment ToAssignment(EscalationTarget? target) => new(target?.AssigneeId, target?.TeamId, null);

    private async Task<string?> FindAssignRefusalAsync(
        WorkOrder work, EscalationTarget target, CancellationToken cancellationToken)
    {
        if (!WorkOrderRules.Allows(work.Status, WorkOrderAction.Assign))
        {
            return WrongStatus;
        }

        if (target.AssigneeId is { } person ? work.AssigneeId == person : work.TeamId == target.TeamId)
        {
            return "automation.already_there";
        }

        // A planned time belongs to a person and a planner. A rule does not give it back.
        if (await context.Bookings.AnyAsync(
            row => row.WorkOrderId == work.Id && row.ReleasedAt == null && row.MembershipId != target.AssigneeId,
            cancellationToken))
        {
            return "automation.booked";
        }

        return await assignments.AllowsAsync(ToAssignment(target), work.FacilityId, WorkKind.Of(work), cancellationToken)
            ? null
            : WrongTarget;
    }

    private async Task<string?> FindFollowUpRefusalAsync(
        WorkOrder work, RuleFollowUp followUp, Guid publisherId, CancellationToken cancellationToken)
    {
        // Nobody has agreed to the request yet, or somebody has said no.
        if (work.Status is WorkOrderStatus.PendingApproval or WorkOrderStatus.Rejected)
        {
            return WrongStatus;
        }

        if (await context.ReadLimitsAsync(publisherId, cancellationToken) is { } limits
            && !limits.Contains(followUp.WorkTypeId))
        {
            return "work_type_grant.not_allowed";
        }

        var isPossible = await works.IsUsableAsync(new WorkPlace(work.FacilityId, work.LocationId), cancellationToken)
            && (work.AssetId is null || await context.Assets.AnyAsync(
                row => row.Id == work.AssetId && row.IsActive && row.FacilityId == work.FacilityId, cancellationToken))
            && await context.WorkTypes.AnyAsync(row => row.Id == followUp.WorkTypeId && row.IsActive, cancellationToken)
            && await assignments.AllowsAsync(
                ToAssignment(followUp.Target), work.FacilityId, new(followUp.WorkTypeId, work.CategoryId), cancellationToken);
        return isPossible ? null : WrongTarget;
    }

    private async Task<Guid?> FollowUpAsync(
        WorkOrder work, RuleFollowUp followUp, AutomationVersion version, CancellationToken cancellationToken)
    {
        DateTimeOffset? due = followUp.DueInDays is { } days ? clock.GetUtcNow().AddDays(days) : null;
        var made = await works.MakeAsync(
            new WorkTemplate(
                work.TenantId, work.AssetId, work.CategoryId, followUp.WorkTypeId, followUp.Priority, followUp.Title,
                $"{work.Number} {work.Title}\n\n{followUp.Description}", EstimateMinutes: null, due,
                followUp.Target?.AssigneeId, followUp.Target?.TeamId, DepartmentId: null, RecursFromId: null,
                version.PublishedBy, KeepsCategory: true),
            new WorkPlace(work.FacilityId, work.LocationId), cancellationToken);
        events.Audit(
            "work_order.created", WorkOrder.Subject, made.Id, actorUserId: null,
            new { ruleVersionId = version.Id });
        return made.Id;
    }
}
