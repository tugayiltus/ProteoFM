using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Attempted">What the person has tried already.</param>
/// <param name="Need">The skill or the help that the work needs.</param>
public sealed record NewSupportRequest([property: JsonRequired] SupportKind Kind, string Attempted, string Need);

/// <param name="Version">The version of the work that the decision is based on.</param>
/// <param name="AssigneeId">Who takes the work over. Only for a handover.</param>
public sealed record SupportApproval([property: JsonRequired] int Version, Guid? AssigneeId, string? Note);

/// <param name="Note">Why. The person who asked reads it.</param>
public sealed record SupportRefusal(string Note);

/// <param name="PersonName">Who asked.</param>
/// <param name="ToName">Who got the work with the approval of a handover.</param>
public sealed record SupportRequestItem(
    Guid Id, SupportKind Kind, SupportState State, string? PersonName, string Attempted, string Need,
    DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? DecidedByName, string? DecisionNote, string? ToName);

/// <summary>A request that waits for a planner, with the work it belongs to.</summary>
public sealed record WaitingSupportRequest(
    Guid Id, Guid WorkOrderId, string Number, string Title, SupportKind Kind, string? PersonName, string Need,
    DateTimeOffset CreatedAt);

/// <summary>
/// The request for support or for a handover, and the decision about it (ADR-0064). A pause has nothing to do with it: it
/// belongs to the technician alone and waits for nobody.
/// </summary>
public sealed class SupportRequestService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, AssignmentService assignments,
    BookingRules bookings, PersonDirectory people, Notifier notifier, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string AlreadyWaiting = "support_request.waiting";
    private const string AlreadyDecided = "support_request.decided";

    /// <summary>Only the person who does the work asks. The assignment, the state and the time stay as they are.</summary>
    public Task<SupportRequestItem> AskAsync(
        ActiveSession active, Guid workOrderId, NewSupportRequest request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(request.Kind))
        {
            throw FieldChecks.NotSupported("kind");
        }

        errors.CheckText("attempted", request.Attempted, Lengths.Comment);
        errors.CheckText("need", request.Need, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            // The clearing of personal data holds the organization alone, so no words come after it.
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockWorkOrderAsync(workOrderId, token);
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            if (!await reader.IsWorkerAsync(work, grants, active.UserId, token))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            if (!WorkSupportRequest.IsInHand(work.Status))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            WorkOrderRefusals.RefuseSample(work);
            var open = await context.WorkSupportRequests
                .SingleOrDefaultAsync(row => row.WorkOrderId == work.Id && row.State == SupportState.Waiting, token);
            if (open?.IsWaitingFor(work) == true)
            {
                throw new RejectedException(RejectionKind.Conflict, AlreadyWaiting);
            }

            if (open is not null)
            {
                // It belonged to somebody who had the work before. The database allows one that waits.
                open.State = SupportState.Lapsed;
                await context.SaveOrRejectAsync(AlreadyWaiting, token);
            }

            var row = new WorkSupportRequest
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                WorkOrderId = work.Id,
                Kind = request.Kind,
                MembershipId = work.AssigneeId!.Value,
                Attempted = request.Attempted.Trim(),
                Need = request.Need.Trim(),
                State = SupportState.Waiting,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("work_order.support_requested", WorkOrder.Subject, work.Id, active.UserId, new { row.Kind });
            var planners = await notifier.PlannersOfAsync(work, token);
            notifier.Notify(
                work, $"support_requested:{row.Id}", active.UserId,
                planners.Select(user => new NotificationTarget(user, NotificationKind.SupportRequested)));
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(AlreadyWaiting, token);
            return (await DescribeAsync(work, [row], token))[0];
        }, cancellationToken);
    }

    /// <summary>Everything that was asked for one piece of work, the newest first.</summary>
    public Task<IReadOnlyList<SupportRequestItem>> ReadAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            var rows = await context.WorkSupportRequests.AsNoTracking().Where(row => row.WorkOrderId == work.Id)
                .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).ToListAsync(token);
            return await DescribeAsync(work, rows, token);
        }, cancellationToken);
    }

    /// <summary>What waits for a planner, the oldest first.</summary>
    public Task<Page<WaitingSupportRequest>> ListAsync(
        ActiveSession active, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var planned = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var isEverywhere = planned.IsWholeOrganization;
            var plannedIds = planned.FacilityIds ?? [];
            var works = reader.Visible(grants, active.UserId).AsNoTracking().Where(work =>
                (isEverywhere || plannedIds.Contains(work.FacilityId))
                && (facilityId == null || work.FacilityId == facilityId)
                && (work.Status == WorkOrderStatus.Assigned || work.Status == WorkOrderStatus.Viewed
                    || work.Status == WorkOrderStatus.InProgress || work.Status == WorkOrderStatus.OnHold));
            var rows = context.WorkSupportRequests.AsNoTracking().Where(row => row.State == SupportState.Waiting)
                .Join(
                    works, row => new { Id = row.WorkOrderId, Person = (Guid?)row.MembershipId },
                    work => new { work.Id, Person = work.AssigneeId }, (row, work) => new { Row = row, Work = work });
            var found = await rows.OrderBy(item => item.Row.CreatedAt).ThenBy(item => item.Row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var names = await NamesOfAsync(found.Select(item => item.Row.MembershipId), token);
            return new Page<WaitingSupportRequest>(
                [.. found.Select(item => new WaitingSupportRequest(
                    item.Row.Id, item.Work.Id, item.Work.Number, item.Work.Title, item.Row.Kind,
                    names.GetValueOrDefault(item.Row.MembershipId), item.Row.Need, item.Row.CreatedAt))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// Says yes. Help changes nothing about the work. A handover gives it to somebody else in the same transaction: the
    /// running time ends once, and what was done stays. The next person fulfils the same conditions as for a booking
    /// (ADR-0061), apart from the shift, because a handover has no time.
    /// </summary>
    public async Task<SupportRequestItem> ApproveAsync(
        ActiveSession active, Guid workOrderId, Guid id, SupportApproval approval, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(approval);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", approval.Note, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        var (kind, teamId, departmentId) = await access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            RequirePlanner(grants, work);
            return ((await FindAsync(work, id, token)).Kind, work.TeamId, work.DepartmentId);
        }, cancellationToken);
        if (kind is SupportKind.Support)
        {
            return approval.AssigneeId is null
                ? await DecideAsync(
                    active, workOrderId, id, SupportState.Approved, approval.Note, approval.Version, key, location,
                    cancellationToken)
                : throw FieldChecks.NotSupported("assigneeId");
        }

        if (approval.AssigneeId is not { } next)
        {
            throw WorkOrderRefusals.WrongTarget("assigneeId");
        }

        // The queue is the one that was read above. When it changed since, the version no longer fits.
        await assignments.AssignAsync(
            active, workOrderId, new AssignmentChange(approval.Version, next, teamId, departmentId), key, location,
            async (work, token) =>
            {
                var row = await FindAsync(work, id, token);
                RequireWaiting(row, work);
                if (row.MembershipId == next)
                {
                    throw WorkOrderRefusals.WrongTarget("assigneeId");
                }

                await bookings.RequireWithoutTimeAsync(work, next, token);
                row.ToMembershipId = next;
                await CloseAsync(row, work, SupportState.Approved, approval.Note, active.UserId, token);
            }, cancellationToken, holdsGrants: true);
        return (await ReadAsync(active, workOrderId, cancellationToken)).Single(item => item.Id == id);
    }

    /// <summary>Says no. The work stays with the person who has it.</summary>
    public Task<SupportRequestItem> RefuseAsync(
        ActiveSession active, Guid workOrderId, Guid id, SupportRefusal refusal, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("note", refusal.Note, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return DecideAsync(
            active, workOrderId, id, SupportState.Refused, refusal.Note, version: null, key, location, cancellationToken);
    }

    private Task<SupportRequestItem> DecideAsync(
        ActiveSession active, Guid workOrderId, Guid id, SupportState state, string? note, int? version, WriteKey? key,
        string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            // The clearing of personal data holds the organization alone, so no words come after it.
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockWorkOrderAsync(workOrderId, token);
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            RequirePlanner(grants, work);
            var row = await FindAsync(work, id, token);
            RequireWaiting(row, work);
            if (version is { } seen && seen != work.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await CloseAsync(row, work, state, note, active.UserId, token);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(AlreadyDecided, token);
            return (await DescribeAsync(work, [row], token))[0];
        }, cancellationToken);
    }

    private async Task CloseAsync(
        WorkSupportRequest row, WorkOrder work, SupportState state, string? note, Guid userId,
        CancellationToken cancellationToken)
    {
        // Nothing new is written about a person who was cleared. The caller holds the organization.
        var neutral = await PersonalDataClearing.FindNeutralWordsAsync(context, row.MembershipId, cancellationToken);
        row.State = state;
        row.DecidedAt = clock.GetUtcNow();
        row.DecidedBy = userId;
        row.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : neutral ?? note.Trim();
        events.Audit(
            state is SupportState.Approved ? "work_order.support_approved" : "work_order.support_refused",
            WorkOrder.Subject, work.Id, userId, new { row.Kind });
        var asker = await context.Memberships.Where(member => member.Id == row.MembershipId)
            .Select(member => member.UserId).SingleAsync(cancellationToken);
        notifier.Notify(
            work, $"support_decided:{row.Id}", userId, [new NotificationTarget(asker, NotificationKind.SupportDecided)]);
    }

    private static void RequirePlanner(IReadOnlyCollection<AccessGrant> grants, WorkOrder work)
    {
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private static void RequireWaiting(WorkSupportRequest row, WorkOrder work)
    {
        if (!row.IsWaitingFor(work))
        {
            throw new RejectedException(RejectionKind.Conflict, AlreadyDecided);
        }
    }

    private async Task<WorkSupportRequest> FindAsync(WorkOrder work, Guid id, CancellationToken cancellationToken) =>
        await context.WorkSupportRequests
            .SingleOrDefaultAsync(row => row.Id == id && row.WorkOrderId == work.Id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private async Task<IReadOnlyList<SupportRequestItem>> DescribeAsync(
        WorkOrder work, IReadOnlyCollection<WorkSupportRequest> rows, CancellationToken cancellationToken)
    {
        var names = await NamesOfAsync(
            rows.Select(row => row.MembershipId).Concat(rows.Select(row => row.ToMembershipId).OfType<Guid>()),
            cancellationToken);
        var deciders = rows.Select(row => row.DecidedBy).OfType<Guid>().Distinct().ToList();
        var decidedBy = await context.MemberProfiles.Where(profile => deciders.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        return [.. rows.Select(row => new SupportRequestItem(
            row.Id, row.Kind,
            row.State is SupportState.Waiting && !row.IsWaitingFor(work) ? SupportState.Lapsed : row.State,
            names.GetValueOrDefault(row.MembershipId), row.Attempted, row.Need, row.CreatedAt, row.DecidedAt,
            row.DecidedBy is { } decider ? decidedBy.GetValueOrDefault(decider) : null, row.DecisionNote,
            row.ToMembershipId is { } next ? names.GetValueOrDefault(next) : null))];
    }

    private async Task<Dictionary<Guid, string>> NamesOfAsync(
        IEnumerable<Guid> membershipIds, CancellationToken cancellationToken) =>
        (await people.ReadAsync([.. membershipIds.Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
}
