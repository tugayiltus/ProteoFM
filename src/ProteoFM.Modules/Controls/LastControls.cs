using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Opens, repeats and cancels last controls as the work and the findings go on. The callers save.</summary>
public sealed class LastControls(
    ProteoDbContext context, InspectionService inspections, EventRecorder events, TimeProvider clock)
{
    public const string RequestedEvent = "work_order.last_control_requested";

    /// <summary>Asks for the control of work that was finished just now. Example work asks for none.</summary>
    internal async Task RequestAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        if (work.SampleSetId is not null || work.ProcedureVersionId is not { } versionId)
        {
            return;
        }

        var definition = await context.PublishedProcedures.Where(version => version.Id == versionId)
            .Select(version => version.Definition).SingleAsync(cancellationToken);
        if (ProcedureJson.Read(definition).LastControlProcedureId is not { } procedureId)
        {
            return;
        }

        var controlId = await context.NewestVersions([procedureId]).Select(version => version.Id)
            .SingleAsync(cancellationToken);
        var finishedAt = work.SubmittedAt!.Value;
        events.Publish(
            RequestedEvent, $"{work.Id}:{finishedAt.UtcTicks}", new LastControlRequested(work.Id, finishedAt, controlId));
    }

    /// <summary>
    /// A failed control is repeated once every finding of it is closed, as long as the work still stands as it was looked at. The
    /// failed one stays as it is. The caller holds the finding that it closes now.
    /// </summary>
    internal async Task RepeatAsync(Finding closed, Guid userId, CancellationToken cancellationToken)
    {
        if (await FindOfAsync(closed, cancellationToken) is not { } failed)
        {
            return;
        }

        // Two people can close the last two findings at the same moment. The second one waits here and then sees the first.
        await context.LockWorkOrderAsync(failed.WorkOrderId, cancellationToken);
        await context.LockLastControlAsync(failed.Id, cancellationToken);
        var isStanding = await context.WorkOrders.AnyAsync(
            work => work.Id == failed.WorkOrderId && work.SubmittedAt == failed.FinishedAt
                && (work.Status == WorkOrderStatus.PendingReview || work.Status == WorkOrderStatus.Closed),
            cancellationToken);
        if (!isStanding
            || await context.LastControls.AnyAsync(row => row.PreviousId == failed.Id, cancellationToken)
            || await context.Findings.AnyAsync(
                row => row.InspectionId == closed.InspectionId && row.Id != closed.Id && row.State != FindingState.Closed,
                cancellationToken))
        {
            return;
        }

        var next = new LastControl
        {
            Id = Guid.CreateVersion7(),
            TenantId = failed.TenantId,
            FacilityId = failed.FacilityId,
            WorkOrderId = failed.WorkOrderId,
            ProcedureVersionId = failed.ProcedureVersionId,
            FinishedAt = failed.FinishedAt,
            PreviousId = failed.Id,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(next);
        events.Audit("last_control.repeated", LastControl.Subject, next.Id, userId, new { previousId = failed.Id });
    }

    /// <summary>Whether a correction of the finding also has to say what keeps it from happening again.</summary>
    internal async Task<bool> NeedsPreventionAsync(Finding finding, CancellationToken cancellationToken) =>
        await FindOfAsync(finding, cancellationToken) is not null;

    /// <summary>Work that goes back or is cancelled takes a control without a result along. The caller holds the work.</summary>
    internal async Task CancelForWorkAsync(
        WorkOrder work, string reason, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await context.LastControls.Where(row => row.WorkOrderId == work.Id).WithoutResult(context)
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            // Its inspection can have been handed in since. Then it has a result, and that stays.
            if (!await inspections.CancelForLastControlAsync(row.Id, reason, userId, cancellationToken))
            {
                continue;
            }

            row.CancelledAt = clock.GetUtcNow();
            row.CancelReason = reason;
            row.Version++;
            events.Audit("last_control.cancelled", LastControl.Subject, row.Id, userId);
        }
    }

    private Task<LastControl?> FindOfAsync(Finding finding, CancellationToken cancellationToken) =>
        context.LastControls.AsNoTracking().SingleOrDefaultAsync(
            row => context.Inspections.Any(form => form.Id == finding.InspectionId && form.LastControlId == row.Id),
            cancellationToken);
}

/// <summary>Opens the last control that finished work asked for.</summary>
internal sealed class LastControlOpening(ProteoDbContext context, EventRecorder events, TimeProvider clock) : IOutboxConsumer
{
    public string Name => "last-control-opening";

    public string EventType => LastControls.RequestedEvent;

    /// <summary>
    /// The lock of the work lets only one worker look at a time, and a unique index holds behind it. Work that went back or was
    /// cancelled in the meantime needs no control of the finish that is over.
    /// </summary>
    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var request = JsonSerializer.Deserialize<LastControlRequested>(message.Payload, JsonSerializerOptions.Web)!;
        await context.LockWorkOrderAsync(request.WorkOrderId, cancellationToken);
        var facilityId = await context.WorkOrders
            .Where(work => work.Id == request.WorkOrderId && work.SubmittedAt == request.FinishedAt
                && (work.Status == WorkOrderStatus.PendingReview || work.Status == WorkOrderStatus.Closed))
            .Select(work => (Guid?)work.FacilityId).SingleOrDefaultAsync(cancellationToken);
        if (facilityId is null || await context.LastControls.AnyAsync(
            row => row.WorkOrderId == request.WorkOrderId && row.FinishedAt == request.FinishedAt, cancellationToken))
        {
            return;
        }

        var control = new LastControl
        {
            Id = Guid.CreateVersion7(),
            TenantId = message.TenantId,
            FacilityId = facilityId.Value,
            WorkOrderId = request.WorkOrderId,
            ProcedureVersionId = request.ProcedureVersionId,
            FinishedAt = request.FinishedAt,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(control);
        events.Audit("last_control.opened", LastControl.Subject, control.Id, actorUserId: null);
    }
}
