using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.Inspections;

/// <summary>Begins, starts and cancels inspections.</summary>
public sealed class InspectionService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    InspectionReader reader, WorkOrderReader workOrders, PlaceRules places, AssignmentRules assignments,
    ProcedureVersions versions, PermitGate permits, TimeProvider clock)
{
    private const string AssigneeField = "assigneeId";

    public Task<InspectionDetails> CreateAsync(
        ActiveSession active, NewInspection request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        RejectedException.ThrowIfAny(ErrorsOf(request));
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var row = request.WorkOrderId is { } workId
                ? await ForWorkAsync(active, grants, workId, token)
                : await AloneAsync(active, grants, request, token);
            context.Add(row);
            events.Audit(
                "inspection.created", Inspection.Subject, row.Id, active.UserId, new { workOrderId = row.WorkOrderId });
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync("inspection.already_open", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The time in. An inspection of work, and one that a technician plans for themselves, starts at once.</summary>
    public Task<InspectionDetails> StartAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location, CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, key, location, async (row, grants, token) =>
        {
            if (!await reader.IsFilledByAsync(row, grants, active.UserId, token))
            {
                throw InspectionRefusals.Forbidden();
            }

            if (row.StartedAt is not null)
            {
                throw InspectionRefusals.WrongStatus();
            }

            row.StartedAt = clock.GetUtcNow();
            events.Audit("inspection.started", Inspection.Subject, id, active.UserId);
        }, cancellationToken);

    public Task<InspectionDetails> CancelAsync(
        ActiveSession active, Guid id, InspectionCancellation cancellation, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancellation);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", cancellation.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, cancellation.Version, key, location, (row, grants, _) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId))
            {
                throw InspectionRefusals.Forbidden();
            }

            Cancel(row, cancellation.Reason.Trim(), active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Work that is cancelled takes its open inspection along. The caller holds the work and saves.</summary>
    internal async Task CancelForWorkAsync(WorkOrder work, Guid userId, CancellationToken cancellationToken)
    {
        if (await context.Inspections.SingleOrDefaultAsync(
            row => row.WorkOrderId == work.Id && row.Status == InspectionStatus.Open, cancellationToken) is { } open)
        {
            Cancel(open, work.CancelReason!, userId);
            open.Version++;
        }
    }

    /// <summary>A checkpoint that is settled takes its open inspection along. The caller holds the round and saves.</summary>
    internal async Task CancelForCheckpointAsync(
        InspectionRoundCheckpoint checkpoint, Guid userId, CancellationToken cancellationToken)
    {
        await CancelOpenAsync(
            context.Inspections.Where(row => row.RoundCheckpointId == checkpoint.Id), checkpoint.OutcomeReason!, userId,
            cancellationToken);
    }

    /// <summary>
    /// Work that goes back takes the open inspection of its last control along. The caller holds the work and saves. False when
    /// the inspection was handed in at the same moment, so that the control has a result.
    /// </summary>
    internal async Task<bool> CancelForLastControlAsync(
        Guid controlId, string reason, Guid userId, CancellationToken cancellationToken) =>
        await CancelOpenAsync(
            context.Inspections.Where(row => row.LastControlId == controlId), reason, userId, cancellationToken)
        != InspectionStatus.HandedIn;

    /// <summary>Cancels the open one among them, and says how it stands then.</summary>
    private async Task<InspectionStatus?> CancelOpenAsync(
        IQueryable<Inspection> rows, string reason, Guid userId, CancellationToken cancellationToken)
    {
        if (await rows.Where(row => row.Status == InspectionStatus.Open)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken) is not { } id)
        {
            return null;
        }

        // A planner can cancel it at the same moment without what it belongs to.
        await context.LockInspectionAsync(id, cancellationToken);
        var found = await context.Inspections.SingleAsync(row => row.Id == id, cancellationToken);
        if (found.Status == InspectionStatus.Open)
        {
            Cancel(found, reason, userId);
            found.Version++;
        }

        return found.Status;
    }

    private void Cancel(Inspection row, string reason, Guid userId)
    {
        row.Status = InspectionStatus.Cancelled;
        row.CancelledAt = clock.GetUtcNow();
        row.CancelReason = reason;
        events.Audit("inspection.cancelled", Inspection.Subject, row.Id, userId);
    }

    private static Dictionary<string, string[]> ErrorsOf(NewInspection request)
    {
        var errors = new Dictionary<string, string[]>();
        (string Name, object? Value)[] ofAlone =
        [
            ("facilityId", request.FacilityId), ("procedure", request.Procedure),
        ];
        (string Name, object? Value)[] optional =
        [
            (AssigneeField, request.AssigneeId), ("locationId", request.LocationId), ("assetId", request.AssetId),
            ("dueAt", request.DueAt),
        ];
        if (request.WorkOrderId is null)
        {
            foreach (var (name, _) in ofAlone.Where(field => field.Value is null))
            {
                errors[name] = ["required"];
            }
        }
        else
        {
            foreach (var (name, _) in ofAlone.Concat(optional).Where(field => field.Value is not null))
            {
                errors[name] = ["not_supported"];
            }
        }

        return errors;
    }

    private async Task<Inspection> ForWorkAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid workId, CancellationToken cancellationToken)
    {
        await context.LockWorkOrderAsync(workId, cancellationToken);
        var work = await workOrders.FindAsync(grants, active.UserId, workId, cancellationToken);
        if (!await workOrders.IsWorkerAsync(work, grants, active.UserId, cancellationToken))
        {
            throw InspectionRefusals.Forbidden();
        }

        var version = work.ProcedureVersionId ?? throw InspectionRefusals.NoProcedure();
        if (work.Status != WorkOrderStatus.InProgress)
        {
            throw InspectionRefusals.WrongStatus();
        }

        await permits.RequireAsync(work, active.UserId, cancellationToken);
        if (await context.Inspections.AnyAsync(
            row => row.WorkOrderId == workId && row.Status == InspectionStatus.Open, cancellationToken))
        {
            throw InspectionRefusals.AlreadyOpen();
        }

        if (await context.Inspections.AnyAsync(
            row => row.WorkOrderId == workId && row.HandedInAt >= work.RoundStartedAt, cancellationToken))
        {
            throw InspectionRefusals.AlreadyHandedIn();
        }

        var now = clock.GetUtcNow();
        return new Inspection
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            FacilityId = work.FacilityId,
            ProcedureVersionId = version,
            WorkOrderId = workId,
            StartedAt = now,
            CreatedBy = active.UserId,
            CreatedAt = now,
        };
    }

    private async Task<Inspection> AloneAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, NewInspection request, CancellationToken cancellationToken)
    {
        var facilityId = request.FacilityId!.Value;
        Guid? ownId = AssignmentRules.IsTechnician(grants, facilityId)
            ? await context.Memberships.Where(member => member.UserId == active.UserId)
                .Select(member => (Guid?)member.Id).SingleOrDefaultAsync(cancellationToken)
            : null;
        var assigneeId = request.AssigneeId ?? ownId;
        var isOwn = ownId is not null && assigneeId == ownId;
        if (!isOwn && !AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId))
        {
            throw InspectionRefusals.Forbidden();
        }

        if (assigneeId is null)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { [AssigneeField] = ["required"] });
        }

        var locationId = await places.FindAsync(facilityId, request.LocationId, request.AssetId, cancellationToken);
        await assignments.RequireAsync(
            new Assignment(assigneeId, null, null), facilityId, kind: default, cancellationToken);
        var now = clock.GetUtcNow();
        return new Inspection
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            FacilityId = facilityId,
            ProcedureVersionId = await versions.ChooseAsync(request.Procedure!, cancellationToken),
            LocationId = locationId,
            AssetId = request.AssetId,
            AssigneeId = assigneeId,
            DueAt = request.DueAt?.ToUniversalTime(),
            StartedAt = isOwn ? now : null,
            CreatedBy = active.UserId,
            CreatedAt = now,
        };
    }

    private Task<InspectionDetails> ChangeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<Inspection, IReadOnlyCollection<AccessGrant>, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockInspectionAsync(id, token);
            var row = await reader.FindAsync(grants, active.UserId, id, token);
            if (row.Status != InspectionStatus.Open)
            {
                throw InspectionRefusals.WrongStatus();
            }

            if (row.Version != version)
            {
                throw InspectionRefusals.Outdated();
            }

            await change(row, grants, token);
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }
}
