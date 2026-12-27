using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What the history keeps about a step that was passed on. The names of the two people are read like the ones of an assignment.</summary>
internal sealed record StepRecord(Guid StepId, Guid? FromId, Guid? ToId, string Reason)
{
    /// <summary>The name of the event in the history.</summary>
    public const string Action = "request.step_passed_on";

    public static StepRecord Read(string details) =>
        JsonSerializer.Deserialize<StepRecord>(details, JsonSerializerOptions.Web)
        ?? throw new InvalidOperationException("The history of a step is empty.");
}

/// <summary>Moves the steps of a request from one approver to the next. The callers check rights, state and version.</summary>
public sealed class ApprovalSteps(
    ProteoDbContext context, Notifier notifier, WorkOrderAccess people, EventRecorder events, TimeProvider clock)
{
    /// <summary>Notes the approvers of a new request and opens the first step.</summary>
    /// <param name="request">The request.</param>
    /// <param name="approvers">The approvers in their order.</param>
    /// <param name="senderId">The account of the person who asks, or null for a guest.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal async Task AddAsync(
        WorkOrder request, IReadOnlyList<RoutingApprover> approvers, Guid? senderId, CancellationToken cancellationToken)
    {
        RequestApprovalStep[] steps =
        [
            .. approvers.Select((approver, index) => new RequestApprovalStep
            {
                Id = Guid.CreateVersion7(),
                TenantId = request.TenantId,
                WorkOrderId = request.Id,
                Position = index + 1,
                ApproverId = approver.ApproverId,
                AllowedMinutes = approver.AllowedMinutes,
            }),
        ];
        context.AddRange(steps);
        if (steps is [var first, ..])
        {
            await OpenAsync(request, first, senderId, tellsActor: true, cancellationToken);
        }
    }

    /// <summary>The step that waits for a decision. Null when only the last approval is left.</summary>
    internal Task<RequestApprovalStep?> FindOpenAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        context.RequestApprovalSteps.SingleOrDefaultAsync(
            row => row.WorkOrderId == workOrderId && row.OpenedAt != null && row.DecidedAt == null, cancellationToken);

    /// <summary>Ends a step. The ones after it stay closed unless it was approved.</summary>
    internal async Task CloseAsync(
        WorkOrder request, RequestApprovalStep step, ApprovalDecision decision, string? reason, Guid actorUserId,
        CancellationToken cancellationToken)
    {
        step.DecidedAt = clock.GetUtcNow();
        step.Decision = decision;
        step.Reason = reason;
        if (decision == ApprovalDecision.Approved && await context.RequestApprovalSteps.SingleOrDefaultAsync(
            row => row.WorkOrderId == request.Id && row.Position == step.Position + 1, cancellationToken) is { } next)
        {
            await OpenAsync(request, next, actorUserId, tellsActor: true, cancellationToken);
        }
    }

    internal Task PassOnAsync(
        WorkOrder request, RequestApprovalStep step, Guid approverId, Guid actorUserId, CancellationToken cancellationToken)
    {
        step.ApproverId = approverId;

        // Whoever takes the step over knows it already.
        return OpenAsync(request, step, actorUserId, tellsActor: false, cancellationToken);
    }

    /// <summary>
    /// Tells the people who may see and decide the request that the time of its open step has passed, once for each
    /// approver. The step stays with the approver until somebody passes it on, and the version of the request stays.
    /// </summary>
    /// <returns>False when no step is late any more.</returns>
    internal async Task<bool> EscalateAsync(WorkOrder request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var step = await FindOpenAsync(request.Id, cancellationToken);
        if (step is null || step.EscalatedAt is not null || step.DueAt is not { } due || due > now)
        {
            return false;
        }

        step.EscalatedAt = now;
        var users = await people.DecidersOf(request.FacilityId, WorkKind.Of(request)).Select(member => member.UserId)
            .ToListAsync(cancellationToken);
        notifier.Notify(
            request, $"step_late:{step.Id}:{due.UtcTicks}", actorUserId: null,
            users.Select(user => new NotificationTarget(user, NotificationKind.Escalated)));
        events.Audit("request.step_escalated", WorkOrder.Subject, request.Id, null);
        return true;
    }

    /// <summary>
    /// Asks the approver. When this person cannot decide the request any more, the people who can are asked, because
    /// one of them has to pass the step on.
    /// </summary>
    private async Task OpenAsync(
        WorkOrder request, RequestApprovalStep step, Guid? actorUserId, bool tellsActor, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        step.OpenedAt = now;
        step.DueAt = step.AllowedMinutes is { } minutes ? now.AddMinutes(minutes) : null;
        step.EscalatedAt = null;
        var deciders = people.DecidersOf(request.FacilityId, WorkKind.Of(request));
        var users = await deciders.Where(member => member.Id == step.ApproverId).Select(member => member.UserId)
            .ToListAsync(cancellationToken);
        if (users.Count == 0)
        {
            users = await deciders.Select(member => member.UserId).ToListAsync(cancellationToken);
        }

        // The version tells apart a step that comes back to somebody who had it before.
        notifier.Notify(
            request, $"step:{step.Id}:{request.Version}:{step.ApproverId}", actorUserId,
            users.Select(user => new NotificationTarget(user, NotificationKind.ApprovalRequested)), tellsActor);
    }
}
