using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Search">A part of the title or the description, or the number.</param>
/// <param name="FacilityId">Only requests of this facility.</param>
/// <param name="CategoryId">Only requests of this category.</param>
/// <param name="CreatedBefore">Only requests that wait since an earlier time.</param>
public sealed record ApprovalFilter(string? Search, Guid? FacilityId, Guid? CategoryId, DateTimeOffset? CreatedBefore);

/// <summary>Another record about the same thing, to notice a request that was sent twice.</summary>
public sealed record SimilarWork(Guid Id, string Number, string Title, WorkOrderStatus Status);

/// <summary>A request that waits for a decision, with everything the decision needs.</summary>
/// <param name="HasForm">True when the person filled in the form of a service. The details of the work show it.</param>
/// <param name="Similar">Unfinished records about the same asset, or without one, of the same place and category.</param>
public sealed record ApprovalItem(
    Guid Id, string Number, string Title, string Description, Guid FacilityId, IReadOnlyList<string> Place,
    AssetReference? Asset, string CategoryName, WorkPriority Priority, Guid WorkTypeId, string RequesterName,
    DateTimeOffset CreatedAt, IReadOnlyList<PortalFile> Files, bool HasForm, IReadOnlyList<SimilarWork> Similar, int Version);

/// <param name="Version">The version the decision is based on.</param>
/// <param name="Message">What the person who asked reads.</param>
/// <param name="InternalNote">What only the organization reads.</param>
public sealed record Approval(
    int Version, WorkPriority Priority, Guid WorkTypeId, Assignment Assignment, string? Message, string? InternalNote);

/// <param name="Version">The version the decision is based on.</param>
/// <param name="Reason">What the person who asked reads.</param>
/// <param name="InternalNote">What only the organization reads.</param>
public sealed record Rejection(int Version, string Reason, string? InternalNote);

/// <summary>Where a record stands after an action.</summary>
public sealed record WorkOrderState(Guid Id, string Number, WorkOrderStatus Status, int Version);

/// <summary>Decides about requests. The record stays the same one, with its number.</summary>
public sealed class ApprovalService(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, LocationReader locations,
    IdempotencyGuard idempotency, EventRecorder events, SlaClock slaClock, Notifier notifier,
    TimeProvider clock)
{
    private const int MostSimilar = 5;

    public Task<Page<ApprovalItem>> ListAsync(
        ActiveSession active, ApprovalFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var rows = Find(scope, active.UserId, filter);
            var found = await rows.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ApprovalItem>(await DescribeAsync(found, active.UserId, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkOrderState> ApproveAsync(
        ActiveSession active, Guid id, Approval approval, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(approval);
        var assignment = approval.Assignment;
        var errors = new Dictionary<string, string[]>();
        if (approval.Assignment is null)
        {
            errors["assignment"] = ["required"];
        }

        errors.CheckOptionalText("message", approval.Message, Lengths.Comment);
        errors.CheckOptionalText("internalNote", approval.InternalNote, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        return DecideAsync(active, id, approval.Version, WorkOrderAction.Approve, key, location, async (row, token) =>
        {
            if (!await context.WorkTypes.AnyAsync(type => type.Id == approval.WorkTypeId && type.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("workTypeId");
            }

            await assignments.RequireAsync(assignment, row.FacilityId, row.CategoryId, token);
            row.Status = WorkOrderRules.StatusFor(assignment.AssigneeId);
            row.Priority = approval.Priority;
            row.WorkTypeId = approval.WorkTypeId;
            row.AssigneeId = assignment.AssigneeId;
            row.TeamId = assignment.TeamId;
            row.DepartmentId = assignment.DepartmentId;
            row.RequesterMessage = Clean(approval.Message);
            row.InternalNote = Clean(approval.InternalNote);
            events.Audit("request.approved", WorkOrder.Subject, id, active.UserId, assignment);
            await notifier.NotifyAssigneeAsync(row, NotificationKind.Assigned, active.UserId, token);
            NotifyRequester(row, NotificationKind.RequestApproved, active.UserId);
        }, cancellationToken);
    }

    public Task<WorkOrderState> RejectAsync(
        ActiveSession active, Guid id, Rejection rejection, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(rejection);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", rejection.Reason, Lengths.Reason);
        errors.CheckOptionalText("internalNote", rejection.InternalNote, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        return DecideAsync(active, id, rejection.Version, WorkOrderAction.Reject, key, location, (row, _) =>
        {
            row.Status = WorkOrderStatus.Rejected;
            row.RequesterMessage = rejection.Reason.Trim();
            row.InternalNote = Clean(rejection.InternalNote);
            events.Audit("request.rejected", WorkOrder.Subject, id, active.UserId);
            NotifyRequester(row, NotificationKind.RequestRejected, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>An event of its own, because somebody who gets their own request as work is told about both.</summary>
    private void NotifyRequester(WorkOrder row, NotificationKind kind, Guid actorUserId) => notifier.Notify(
        row, Notifier.StepKey(row, kind), actorUserId, [new NotificationTarget(row.CreatedBy, kind)]);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private Task<WorkOrderState> DecideAsync(
        ActiveSession active, Guid id, int version, WorkOrderAction action, WriteKey? key, string location,
        Func<WorkOrder, CancellationToken, Task> decide, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await context.LockWorkOrderAsync(id, token);
            var row = await context.WorkOrders.WithoutForeignSensitive(context, active.UserId)
                .SingleOrDefaultAsync(row => row.Id == id && row.IsRequest, token);
            if (row is null || !scope.Includes(row.FacilityId))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            if (!WorkOrderRules.Allows(row.Status, action))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            if (row.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await decide(row, token);
            await slaClock.FollowAsync(row, token);
            row.DecidedAt = clock.GetUtcNow();
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return new WorkOrderState(row.Id, row.Number, row.Status, row.Version);
        }, cancellationToken);

    private IQueryable<WorkOrder> Find(AccessScope scope, Guid userId, ApprovalFilter filter)
    {
        var rows = context.WorkOrders.AsNoTracking().WithoutForeignSensitive(context, userId).Where(row =>
            row.Status == WorkOrderStatus.PendingApproval && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
            && (filter.CategoryId == null || row.CategoryId == filter.CategoryId)
            && (filter.CreatedBefore == null || row.CreatedAt < filter.CreatedBefore));
        if (scope.FacilityIds is { } ids)
        {
            rows = rows.Where(row => ids.Contains(row.FacilityId));
        }

        return WorkOrderReader.Search(rows, filter.Search);
    }

    private async Task<IReadOnlyList<ApprovalItem>> DescribeAsync(
        List<WorkOrder> rows, Guid userId, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToList();
        var categoryIds = rows.Select(row => row.CategoryId).ToList();
        var categories = await context.RequestCategories.Where(row => categoryIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var assetIds = rows.Select(row => row.AssetId).ToList();
        var assets = await context.Assets.Where(row => assetIds.Contains(row.Id))
            .Select(row => new AssetReference(row.Id, row.Code, row.Name, row.SampleSetId != null))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var userIds = rows.Select(row => row.CreatedBy).ToList();
        var people = await context.MemberProfiles.Where(row => userIds.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
        var files = (await context.Files.AsNoTracking()
            .Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value))
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id)
            .Select(row => new { row.WorkOrderId, File = new PortalFile(row.Id, row.Name, row.Size, row.ScanState) })
            .ToListAsync(cancellationToken)).ToLookup(row => row.WorkOrderId, row => row.File);
        var withForm = await context.RequestAnswerSets.Where(row => ids.Contains(row.WorkOrderId))
            .Select(row => row.WorkOrderId).ToListAsync(cancellationToken);
        var paths = await locations.PathAsync(
            [.. rows.Select(row => row.LocationId ?? row.FacilityId).Distinct()], cancellationToken);
        var items = new List<ApprovalItem>(rows.Count);
        foreach (var row in rows)
        {
            items.Add(new ApprovalItem(
                row.Id, row.Number, row.Title, row.Description, row.FacilityId,
                [.. paths[row.LocationId ?? row.FacilityId].Select(step => step.Name)],
                row.AssetId is { } assetId ? assets[assetId] : null, categories[row.CategoryId!.Value], row.Priority,
                row.WorkTypeId, people.GetValueOrDefault(row.CreatedBy, string.Empty), row.CreatedAt,
                [.. files[row.Id]], withForm.Contains(row.Id), await FindSimilarAsync(row, userId, cancellationToken), row.Version));
        }

        return items;
    }

    private async Task<IReadOnlyList<SimilarWork>> FindSimilarAsync(
        WorkOrder row, Guid userId, CancellationToken cancellationToken) =>
        [
            .. (await context.WorkOrders.AsNoTracking().WithoutForeignSensitive(context, userId)
                .Where(other => other.Id != row.Id && other.FacilityId == row.FacilityId
                    && other.Status != WorkOrderStatus.Closed && other.Status != WorkOrderStatus.Rejected
                    && other.Status != WorkOrderStatus.Cancelled
                    && (row.AssetId != null
                        ? other.AssetId == row.AssetId
                        : other.LocationId == row.LocationId && other.CategoryId == row.CategoryId))
                .OrderByDescending(other => other.CreatedAt).ThenByDescending(other => other.Id)
                .Take(MostSimilar).ToListAsync(cancellationToken))
                .Select(other => new SimilarWork(other.Id, other.Number, other.Title, other.Status)),
        ];
}
