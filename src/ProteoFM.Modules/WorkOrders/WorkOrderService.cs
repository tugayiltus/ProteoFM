using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkPermits;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Work that a planner enters directly, without a request.</summary>
/// <param name="FacilityId">Where the work is. It cannot be changed later.</param>
/// <param name="LocationId">A place in the facility. Without it, the place of the asset counts.</param>
/// <param name="AssetId">An active asset of the facility.</param>
/// <param name="DueAt">When it has to be done.</param>
/// <param name="EstimateMinutes">How long it takes, 1 to 10,080 minutes.</param>
/// <param name="RemindAt">When the assigned person, or else the planner, is reminded.</param>
/// <param name="Assignment">Who does it. Without a person the work is open.</param>
/// <param name="TemplateId">The template that filled the form. Its procedure comes along, in the newest version.</param>
/// <param name="Procedure">A procedure without a template, or another version of the one that the template names.</param>
/// <param name="Proof">What the field rules of the type ask for before the work exists.</param>
public sealed record NewWorkOrder(
    [property: JsonRequired] Guid FacilityId, Guid? LocationId, Guid? AssetId, Guid? CategoryId,
    [property: JsonRequired] Guid WorkTypeId, [property: JsonRequired] WorkPriority Priority, string Title,
    string Description, DateTimeOffset? DueAt, int? EstimateMinutes, DateTimeOffset? RemindAt,
    Assignment? Assignment, Guid? TemplateId = null, ProcedureChoice? Procedure = null,
    CreationProof? Proof = null);

/// <param name="Version">The version the change is based on.</param>
/// <param name="CategoryId">Work that came from a request keeps a category.</param>
/// <param name="RemindAt">A new time gives a new reminder.</param>
public sealed record WorkOrderChange(
    [property: JsonRequired] int Version, Guid? LocationId, Guid? AssetId, Guid? CategoryId,
    [property: JsonRequired] Guid WorkTypeId, [property: JsonRequired] WorkPriority Priority, string Title,
    string Description, DateTimeOffset? DueAt, int? EstimateMinutes, DateTimeOffset? RemindAt);

/// <param name="Version">The version the decision is based on.</param>
/// <param name="Reason">Why the work is not done.</param>
public sealed record WorkOrderCancellation([property: JsonRequired] int Version, string Reason);

/// <summary>Enters, changes and cancels work.</summary>
public sealed class WorkOrderService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, PlaceRules places,
    AssignmentRules assignments, WorkOrderNumbers numbers, IdempotencyGuard idempotency, EventRecorder events,
    WorkTimer timer, SlaClock slaClock, Notifier notifier, RecurrenceService recurrences, BookingKeeper bookings,
    ProcedureVersions versions, InspectionService inspections, FieldRuleGate fieldRules, PermitGate permits,
    LastControls lastControls, StockLedger stock,
    TimeProvider clock)
{
    internal const int LongestEstimate = 7 * 24 * 60;

    public Task<WorkOrderDetails> CreateAsync(
        ActiveSession active, NewWorkOrder work, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        CreateAsync(active, work, key, collection, (_, _) => Task.CompletedTask, cancellationToken);

    /// <param name="complete">Adds what belongs to the new work. It is stored together with the work.</param>
    /// <param name="before">Holds and checks what the work is made for, before anything else is locked.</param>
    internal Task<WorkOrderDetails> CreateAsync(
        ActiveSession active, NewWorkOrder work, WriteKey? key, string collection,
        Func<WorkOrder, CancellationToken, Task> complete, CancellationToken cancellationToken,
        Func<CancellationToken, Task>? before = null)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(work);
        RejectedException.ThrowIfAny(ErrorsOf(work.Title, work.Description, work.EstimateMinutes));
        var assignment = work.Assignment ?? new Assignment(null, null, null);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            if (before is not null)
            {
                await before(token);
            }

            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId))
            {
                throw Forbidden();
            }

            var place = await places.FindAsync(work.FacilityId, work.LocationId, work.AssetId, token);
            await RequireCatalogAsync(active, work.FacilityId, work.CategoryId, work.WorkTypeId, current: null, token);
            await context.RequireWorkTypeAsync(active.UserId, work.WorkTypeId, token);
            await assignments.RequireAsync(assignment, work.FacilityId, new(work.WorkTypeId, work.CategoryId), token);
            var procedureVersionId = await versions.ForNewWorkAsync(work.TemplateId, work.Procedure, token);
            var id = Guid.CreateVersion7();
            var fieldRuleVersionId = await fieldRules.CreateAsync(
                new(
                    id, active.TenantId, work.FacilityId, work.AssetId, work.WorkTypeId, active.UserId, work.Proof),
                token);

            // Last, because everybody else who needs a number waits from here on.
            var (year, sequence) = await numbers.TakeAsync(active.TenantId, token);
            var created = new WorkOrder
            {
                Id = id,
                TenantId = active.TenantId,
                Year = year,
                Sequence = sequence,
                IsRequest = false,
                TemplateId = work.TemplateId,
                ProcedureVersionId = procedureVersionId,
                FieldRuleVersionId = fieldRuleVersionId,
                Status = WorkOrderRules.StatusFor(assignment.AssigneeId),
                FacilityId = work.FacilityId,
                LocationId = place,
                AssetId = work.AssetId,
                CategoryId = work.CategoryId,
                WorkTypeId = work.WorkTypeId,
                Priority = work.Priority,
                Title = work.Title.Trim(),
                Description = work.Description.Trim(),
                DueAt = work.DueAt?.ToUniversalTime(),
                EstimateMinutes = work.EstimateMinutes,
                RemindAt = work.RemindAt?.ToUniversalTime(),
                AssigneeId = assignment.AssigneeId,
                TeamId = assignment.TeamId,
                DepartmentId = assignment.DepartmentId,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(created);
            await context.CopyMaterialsAsync(created, created.TemplateId, active.UserId, created.CreatedAt, token);
            await slaClock.StartAsync(created, isReopened: false, token);
            events.Audit("work_order.created", WorkOrder.Subject, created.Id, active.UserId, assignment);
            await notifier.NotifyFirstAssigneeAsync(created, active.UserId, token);
            await complete(created, token);
            idempotency.Complete(key, $"{collection}/{created.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(created, grants, active.UserId, token);
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> UpdateAsync(
        ActiveSession active, Guid id, WorkOrderChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        RejectedException.ThrowIfAny(ErrorsOf(change.Title, change.Description, change.EstimateMinutes));
        return ChangeAsync(active, id, change.Version, WorkOrderAction.Edit, key: null, string.Empty, async (row, token) =>
        {
            if (row.IsRequest && change.CategoryId is null)
            {
                RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["categoryId"] = ["required"] });
            }

            var place = await places.FindAsync(row, change.LocationId, change.AssetId, token);
            await RequireCatalogAsync(active, row.FacilityId, change.CategoryId, change.WorkTypeId, row, token);
            await context.RequireWorkTypeAsync(active.UserId, change.WorkTypeId, token);
            if (change.WorkTypeId != row.WorkTypeId)
            {
                await assignments.RequireTypeAsync(row.AssigneeId, change.WorkTypeId, token);
            }

            var movesScope = row.LocationId != place || row.AssetId != change.AssetId || row.CategoryId != change.CategoryId
                || row.WorkTypeId != change.WorkTypeId;
            await permits.KeepNeedsAsync(row, change.WorkTypeId, change.CategoryId, active.UserId, token);
            row.LocationId = place;
            row.AssetId = change.AssetId;
            row.CategoryId = change.CategoryId;
            row.FieldRuleVersionId = await fieldRules.ChangeTypeAsync(row, change.WorkTypeId, active.UserId, token);
            row.WorkTypeId = change.WorkTypeId;
            row.Priority = change.Priority;
            row.Title = change.Title.Trim();
            row.Description = change.Description.Trim();
            row.DueAt = change.DueAt?.ToUniversalTime();
            row.EstimateMinutes = change.EstimateMinutes;
            if (row.RemindAt != change.RemindAt)
            {
                row.RemindAt = change.RemindAt?.ToUniversalTime();
                row.RemindedAt = null;
            }

            events.Audit("work_order.updated", WorkOrder.Subject, id, active.UserId);
            if (movesScope)
            {
                await permits.FollowAsync(row, active.UserId, token);
            }
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> CancelAsync(
        ActiveSession active, Guid id, WorkOrderCancellation cancellation, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancellation);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", cancellation.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, cancellation.Version, WorkOrderAction.Cancel, key, location, async (row, token) =>
        {
            await permits.RequireHandedBackAsync(id, token);
            row.Status = WorkOrderStatus.Cancelled;
            row.CancelReason = cancellation.Reason.Trim();
            row.PostponedUntil = null;
            await timer.StopAsync(id, token);
            await inspections.CancelForWorkAsync(row, active.UserId, token);
            await lastControls.CancelForWorkAsync(row, row.CancelReason, active.UserId, token);
            await stock.ReleaseForWorkAsync(id, active.UserId, token);
            events.Audit("work_order.cancelled", WorkOrder.Subject, id, active.UserId);
            await notifier.NotifyAssigneeAsync(row, NotificationKind.Cancelled, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>What is wrong with these fields. A template has them too.</summary>
    internal static Dictionary<string, string[]> ErrorsOf(string? title, string? description, int? estimate)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", title, Lengths.Name);
        errors.CheckText("description", description, Lengths.Description);
        if (estimate is < 1 or > LongestEstimate)
        {
            errors["estimateMinutes"] = ["work_order.estimate_range"];
        }

        return errors;
    }

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <param name="holdsGrants">Shares the organization before the work is locked. Nobody is cleared until the end.</param>
    internal Task<WorkOrderDetails> ChangeAsync(
        ActiveSession active, Guid id, int version, WorkOrderAction action, WriteKey? key, string location,
        Func<WorkOrder, CancellationToken, Task> change, CancellationToken cancellationToken,
        Func<WorkOrder, IReadOnlyCollection<AccessGrant>, CancellationToken, Task>? record = null,
        bool holdsGrants = false)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (read, token) =>
        {
            await idempotency.EnterAsync(key, token);
            // Ended time gets its cost here, so a rate that is just being added has to be visible first.
            await context.ShareTenantAsync(active.TenantId, token);
            var grants = holdsGrants ? await context.HoldGrantsAsync(active, token) : read;
            await context.LockWorkOrderAsync(id, token);
            var row = await reader.FindAsync(grants, active.UserId, id, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId))
            {
                throw Forbidden();
            }

            if (!WorkOrderRules.Allows(row.Status, action))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            if (row.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(row, token);
            await slaClock.FollowAsync(row, token);
            await bookings.FollowAsync(row, token);
            await recurrences.FollowAsync(row, token);
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            if (record is not null)
            {
                await record(row, grants, token);
            }

            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Work gets into a sensitive category only through somebody who handles it, and only with a person and a queue that do.
    /// It never gets out, because everybody could read it then.
    /// </summary>
    private async Task RequireSensitiveAsync(
        Guid userId, Guid facilityId, Guid? categoryId, WorkOrder? current, CancellationToken cancellationToken)
    {
        if (await context.IsSensitiveAsync(categoryId, cancellationToken))
        {
            if (!await context.Memberships.Where(member => member.UserId == userId)
                .WhoMayHandle(context, categoryId, facilityId).AnyAsync(cancellationToken))
            {
                throw WorkOrderRefusals.WrongTarget("categoryId");
            }

            if (current is not null)
            {
                await assignments.RequireAsync(
                    new Assignment(current.AssigneeId, current.TeamId, current.DepartmentId), facilityId,
                    new(null, categoryId), cancellationToken);
            }
        }
        else if (await context.IsSensitiveAsync(current?.CategoryId, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("categoryId");
        }
    }

    /// <summary>A category and a kind have to be active, unless the record already has them.</summary>
    private async Task RequireCatalogAsync(
        ActiveSession active, Guid facilityId, Guid? categoryId, Guid typeId, WorkOrder? current,
        CancellationToken cancellationToken)
    {
        if (categoryId is not null && categoryId != current?.CategoryId)
        {
            await context.ShareCategoryAsync(categoryId, cancellationToken);
            if (!await context.RequestCategories.AnyAsync(
                row => row.Id == categoryId && row.IsActive, cancellationToken))
            {
                throw WorkOrderRefusals.WrongTarget("categoryId");
            }
        }

        if (current is null || categoryId != current.CategoryId)
        {
            await RequireSensitiveAsync(active.UserId, facilityId, categoryId, current, cancellationToken);
        }

        if (typeId != current?.WorkTypeId && !await context.WorkTypes.AnyAsync(
            row => row.Id == typeId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("workTypeId");
        }
    }
}
