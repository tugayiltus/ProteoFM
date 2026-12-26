using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Search">A part of the title or the description, or the number.</param>
/// <param name="FacilityId">Only requests of this facility.</param>
/// <param name="CategoryId">Only requests of this category.</param>
/// <param name="CreatedBefore">Only requests that wait since an earlier time.</param>
/// <param name="DepartmentId">Only requests of people of this department.</param>
/// <param name="WaitingForMe">
/// Only requests that this person can move on: an own step, a step whose approver cannot decide any more, or the last approval.
/// </param>
public sealed record ApprovalFilter(
    string? Search, Guid? FacilityId, Guid? CategoryId, DateTimeOffset? CreatedBefore, Guid? DepartmentId = null,
    bool WaitingForMe = false);

/// <summary>What the rules said about a request.</summary>
/// <param name="Number">The number of the version of the rules.</param>
/// <param name="RuleId">The rule that decided.</param>
/// <param name="RuleName">Its name in that version.</param>
/// <param name="Target">Who gets the work when the last approval names nobody.</param>
/// <param name="EstimateMinutes">The time that the work is expected to take.</param>
public sealed record ApprovalRoute(int Number, Guid RuleId, string RuleName, Assignment Target, int? EstimateMinutes);

/// <summary>One step before the last approval.</summary>
/// <param name="ApproverId">The membership of the approver.</param>
/// <param name="MayDecide">False when the approver has lost the right, so that others can pass the step on.</param>
/// <param name="OpenedAt">Since when the approver is asked. Empty while an earlier step is open.</param>
/// <param name="Reason">What the approver wrote.</param>
public sealed record ApprovalStepItem(
    Guid Id, int Position, Guid ApproverId, string ApproverName, bool MayDecide, DateTimeOffset? OpenedAt,
    DateTimeOffset? DueAt, DateTimeOffset? DecidedAt, ApprovalDecision? Decision, string? Reason);

/// <summary>Another record about the same thing, to notice a request that was sent twice.</summary>
public sealed record SimilarWork(Guid Id, string Number, string Title, WorkOrderStatus Status);

/// <summary>A request that waits for a decision, with everything the decision needs.</summary>
/// <param name="HasForm">True when the person filled in the form of a service. The details of the work show it.</param>
/// <param name="Form">The answers in the form.</param>
/// <param name="Route">What the rules said, or null for a request that no rule fits.</param>
/// <param name="Steps">The steps before the last approval, in their order. Decided ones stay in the list.</param>
/// <param name="Similar">Unfinished records about the same asset, or without one, of the same place and category.</param>
public sealed record ApprovalItem(
    Guid Id, string Number, string Title, string Description, Guid FacilityId, IReadOnlyList<string> Place,
    AssetReference? Asset, string CategoryName, WorkPriority Priority, Guid WorkTypeId, string RequesterName,
    DateTimeOffset CreatedAt, IReadOnlyList<PortalFile> Files, bool HasForm, IReadOnlyList<SimilarWork> Similar, int Version,
    RequestForm? Form, ApprovalRoute? Route, IReadOnlyList<ApprovalStepItem> Steps);

/// <param name="Version">The version the decision is based on.</param>
/// <param name="Message">What the person who asked reads.</param>
/// <param name="InternalNote">What only the organization reads.</param>
/// <param name="Assignment">Who does the work. Without any value the target of the rule counts, when a rule decided.</param>
public sealed record Approval(
    int Version, WorkPriority Priority, Guid WorkTypeId, Assignment Assignment, string? Message, string? InternalNote);

/// <param name="Version">The version the decision is based on.</param>
/// <param name="Reason">What the person who asked reads.</param>
/// <param name="InternalNote">What only the organization reads.</param>
public sealed record Rejection(int Version, string Reason, string? InternalNote);

/// <param name="Version">The version the decision is based on.</param>
/// <param name="Reason">Why, for the organization.</param>
public sealed record StepApproval(int Version, string? Reason);

/// <param name="Version">The version the change is based on.</param>
/// <param name="ApproverId">The membership of the person who decides from now on.</param>
/// <param name="Reason">Why, for the organization.</param>
public sealed record StepTransfer(int Version, Guid ApproverId, string Reason);

/// <summary>Where a record stands after an action.</summary>
public sealed record WorkOrderState(Guid Id, string Number, WorkOrderStatus Status, int Version);

/// <summary>Decides about requests. The record stays the same one, with its number.</summary>
public sealed class ApprovalService(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, LocationReader locations,
    IdempotencyGuard idempotency, EventRecorder events, SlaClock slaClock, Notifier notifier,
    RequestRouter router, ApprovalSteps steps, WorkOrderAccess people, PersonDirectory directory, RequestForms forms,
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
        var given = approval.Assignment;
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

            var route = (await router.ReadAsync([id], token)).GetValueOrDefault(id)?.Rule.Result;
            var assignment = route is not null && given.IsEmpty ? route.Target : given;

            // Also for the target of the rule: the person or the queue can be gone since it was published.
            await assignments.RequireAsync(assignment, row.FacilityId, row.CategoryId, token);
            row.EstimateMinutes = route?.EstimateMinutes ?? row.EstimateMinutes;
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
        Check(rejection);
        return DecideAsync(active, id, rejection.Version, WorkOrderAction.Reject, key, location, (row, _) =>
        {
            Reject(row, rejection, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Says yes in one step. The request keeps waiting for the next step or for the last approval.</summary>
    public Task<WorkOrderState> ApproveStepAsync(
        ActiveSession active, Guid id, Guid stepId, StepApproval approval, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(approval);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("reason", approval.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return DecideStepAsync(active, id, stepId, approval.Version, WorkOrderAction.Approve, key, location, async (row, step, token) =>
        {
            await RequireApproverAsync(active, step, token);
            await steps.CloseAsync(row, step, ApprovalDecision.Approved, Clean(approval.Reason), active.UserId, token);
            events.Audit("request.step_approved", WorkOrder.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Says no in one step, which refuses the request.</summary>
    public Task<WorkOrderState> RejectStepAsync(
        ActiveSession active, Guid id, Guid stepId, Rejection rejection, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(rejection);
        Check(rejection);
        return DecideStepAsync(active, id, stepId, rejection.Version, WorkOrderAction.Reject, key, location, async (row, step, token) =>
        {
            await RequireApproverAsync(active, step, token);
            await steps.CloseAsync(row, step, ApprovalDecision.Rejected, rejection.Reason.Trim(), active.UserId, token);
            Reject(row, rejection, active.UserId);
        }, cancellationToken);
    }

    /// <summary>
    /// Gives an open step to another person who may decide the request. The approver can always do so. Others can when the
    /// approver may not decide any more or has let the time pass.
    /// </summary>
    public Task<WorkOrderState> PassStepOnAsync(
        ActiveSession active, Guid id, Guid stepId, StepTransfer transfer, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(transfer);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", transfer.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return DecideStepAsync(active, id, stepId, transfer.Version, WorkOrderAction.Approve, key, location, async (row, step, token) =>
        {
            var deciders = people.DecidersOf(row.FacilityId, row.CategoryId);
            if (step.DueAt is not { } due || due > clock.GetUtcNow())
            {
                if (await deciders.AnyAsync(member => member.Id == step.ApproverId, token))
                {
                    await RequireApproverAsync(active, step, token);
                }
            }

            // A person has one step of a request at most, as in the rules.
            if (await context.RequestApprovalSteps.AnyAsync(
                    other => other.WorkOrderId == id && other.ApproverId == transfer.ApproverId, token)
                || !await deciders.AnyAsync(member => member.Id == transfer.ApproverId, token))
            {
                throw WorkOrderRefusals.WrongTarget("approverId");
            }

            events.Audit(
                "request.step_passed_on", WorkOrder.Subject, id, active.UserId,
                new StepRecord(step.ApproverId, transfer.ApproverId, transfer.Reason.Trim()));
            await steps.PassOnAsync(row, step, transfer.ApproverId, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The people who may decide this request and have no other step of it, to choose one of them.</summary>
    public Task<Page<PersonItem>> ListApproversAsync(
        ActiveSession active, Guid id, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var row = await FindAsync(scope, active.UserId, id, token);
            var others = context.RequestApprovalSteps.Where(
                step => step.WorkOrderId == id && (step.OpenedAt == null || step.DecidedAt != null));
            return await people.ListAsync(
                people.DecidersOf(row.FacilityId, row.CategoryId).Where(
                    member => !others.Any(step => step.ApproverId == member.Id)), search, page, active.Language, token);
        }, cancellationToken);
    }

    /// <summary>An event of its own, because somebody who gets their own request as work is told about both.</summary>
    private void NotifyRequester(WorkOrder row, NotificationKind kind, Guid actorUserId) => notifier.Notify(
        row, Notifier.StepKey(row, kind), actorUserId, [new NotificationTarget(row.CreatedBy, kind)]);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static void Check(Rejection rejection)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", rejection.Reason, Lengths.Reason);
        errors.CheckOptionalText("internalNote", rejection.InternalNote, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
    }

    private void Reject(WorkOrder row, Rejection rejection, Guid userId)
    {
        row.Status = WorkOrderStatus.Rejected;
        row.RequesterMessage = rejection.Reason.Trim();
        row.InternalNote = Clean(rejection.InternalNote);
        events.Audit("request.rejected", WorkOrder.Subject, row.Id, userId);
        NotifyRequester(row, NotificationKind.RequestRejected, userId);
    }

    private async Task RequireApproverAsync(
        ActiveSession active, RequestApprovalStep step, CancellationToken cancellationToken)
    {
        if (!await context.Memberships.AnyAsync(
            member => member.Id == step.ApproverId && member.UserId == active.UserId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Forbidden, "approval.not_yours");
        }
    }

    /// <summary>The last decision. It has to wait for the steps before it.</summary>
    private Task<WorkOrderState> DecideAsync(
        ActiveSession active, Guid id, int version, WorkOrderAction action, WriteKey? key, string location,
        Func<WorkOrder, CancellationToken, Task> decide, CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, action, key, location, async (row, token) =>
        {
            if (await steps.FindOpenAsync(id, token) is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "approval.step_open");
            }

            await decide(row, token);
        }, cancellationToken);

    /// <summary>A decision inside one step. Another step than the open one is not there for anybody.</summary>
    private Task<WorkOrderState> DecideStepAsync(
        ActiveSession active, Guid id, Guid stepId, int version, WorkOrderAction action, WriteKey? key, string location,
        Func<WorkOrder, RequestApprovalStep, CancellationToken, Task> decide, CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, action, key, location, async (row, token) =>
        {
            var step = await steps.FindOpenAsync(id, token);
            await decide(row, step?.Id == stepId ? step : throw NotFound(), token);
        }, cancellationToken);

    private async Task<WorkOrder> FindAsync(
        AccessScope scope, Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var row = await context.WorkOrders.WithoutForeignSensitive(context, userId)
            .SingleOrDefaultAsync(row => row.Id == id && row.IsRequest, cancellationToken);
        return row is not null && scope.Includes(row.FacilityId) ? row : throw NotFound();
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private Task<WorkOrderState> ChangeAsync(
        ActiveSession active, Guid id, int version, WorkOrderAction action, WriteKey? key, string location,
        Func<WorkOrder, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await context.LockWorkOrderAsync(id, token);
            var row = await FindAsync(scope, active.UserId, id, token);
            if (!WorkOrderRules.Allows(row.Status, action))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            if (row.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(row, token);
            if (row.Status != WorkOrderStatus.PendingApproval)
            {
                await slaClock.FollowAsync(row, token);
                row.DecidedAt = clock.GetUtcNow();
            }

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

        if (filter.DepartmentId is { } departmentId)
        {
            rows = rows.Where(row => context.DepartmentMembers.Any(link => link.DepartmentId == departmentId
                && context.Memberships.Any(member => member.Id == link.MembershipId && member.UserId == row.CreatedBy)));
        }

        if (filter.WaitingForMe)
        {
            var open = context.RequestApprovalSteps.Where(step => step.OpenedAt != null && step.DecidedAt == null);
            var abandoned = people.StepsWithoutDecider();
            rows = rows.Where(row => !open.Any(step => step.WorkOrderId == row.Id)
                || abandoned.Any(step => step.WorkOrderId == row.Id)
                || open.Any(step => step.WorkOrderId == row.Id
                    && context.Memberships.Any(member => member.Id == step.ApproverId && member.UserId == userId)));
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
            .Select(row => new AssetReference(row.Id, row.Code, row.Name))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var userIds = rows.Select(row => row.CreatedBy).ToList();
        var requesters = await context.MemberProfiles.Where(row => userIds.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
        var files = (await context.Files.AsNoTracking()
            .Where(row => row.WorkOrderId != null && ids.Contains(row.WorkOrderId.Value))
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id)
            .Select(row => new { row.WorkOrderId, File = new PortalFile(row.Id, row.Name, row.Size, row.ScanState) })
            .ToListAsync(cancellationToken)).ToLookup(row => row.WorkOrderId, row => row.File);
        var withForm = await context.RequestAnswerSets.Where(row => ids.Contains(row.WorkOrderId))
            .Select(row => row.WorkOrderId).ToListAsync(cancellationToken);
        var routes = await router.ReadAsync(ids, cancellationToken);
        var stepsOf = (await context.RequestApprovalSteps.AsNoTracking().Where(row => ids.Contains(row.WorkOrderId))
            .OrderBy(row => row.Position).ToListAsync(cancellationToken)).ToLookup(row => row.WorkOrderId);
        var approverIds = stepsOf.SelectMany(group => group).Select(step => step.ApproverId).Distinct().ToList();
        var names = (await directory.ReadAsync(approverIds, cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        var paths = await locations.PathAsync(
            [.. rows.Select(row => row.LocationId ?? row.FacilityId).Distinct()], cancellationToken);
        var items = new List<ApprovalItem>(rows.Count);
        foreach (var row in rows)
        {
            var hasForm = withForm.Contains(row.Id);
            var deciders = stepsOf[row.Id].Any()
                ? await people.DecidersOf(row.FacilityId, row.CategoryId).Where(member => approverIds.Contains(member.Id))
                    .Select(member => member.Id).ToListAsync(cancellationToken)
                : [];
            items.Add(new ApprovalItem(
                row.Id, row.Number, row.Title, row.Description, row.FacilityId,
                [.. paths[row.LocationId ?? row.FacilityId].Select(step => step.Name)],
                row.AssetId is { } assetId ? assets[assetId] : null, categories[row.CategoryId!.Value], row.Priority,
                row.WorkTypeId, requesters.GetValueOrDefault(row.CreatedBy, string.Empty), row.CreatedAt,
                [.. files[row.Id]], hasForm, await FindSimilarAsync(row, userId, cancellationToken), row.Version,
                hasForm ? await forms.ReadAsync(row.Id, [.. files[row.Id]], cancellationToken) : null,
                routes.GetValueOrDefault(row.Id) is { } route
                    ? new ApprovalRoute(
                        route.Number, route.Rule.Id, route.Rule.Name, route.Rule.Result.Target, route.Rule.Result.EstimateMinutes)
                    : null,
                [
                    .. stepsOf[row.Id].Select(step => new ApprovalStepItem(
                        step.Id, step.Position, step.ApproverId, names.GetValueOrDefault(step.ApproverId, string.Empty),
                        deciders.Contains(step.ApproverId), step.OpenedAt, step.DueAt, step.DecidedAt, step.Decision,
                        step.Reason)),
                ]));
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
