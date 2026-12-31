using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Gives work to somebody else, or to nobody. What is left out is taken away.</summary>
/// <param name="Version">The version the change is based on.</param>
/// <param name="AssigneeId">The membership of an active technician of the facility.</param>
/// <param name="TeamId">The team whose queue holds the work. Not together with a department.</param>
/// <param name="DepartmentId">The department whose queue holds the work.</param>
public sealed record AssignmentChange(
    [property: JsonRequired] int Version, Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId);

/// <param name="Version">The version the person has seen.</param>
public sealed record WorkOrderClaim([property: JsonRequired] int Version);

/// <summary>What the history keeps about an assignment. Both are null when only the queue changed. Names are looked up when somebody reads it.</summary>
internal sealed record AssignmentRecord(Guid? FromId, Guid? ToId)
{
    public static AssignmentRecord Read(string details) =>
        JsonSerializer.Deserialize<AssignmentRecord>(details, JsonSerializerOptions.Web) ?? new(null, null);

    /// <summary>
    /// Whether somebody ever had one of these work orders before. That stands only in the history. The first person is where
    /// the first move starts.
    /// </summary>
    public static async Task<bool> NamesAsync(
        ProteoDbContext context, IQueryable<WorkOrder> works, Guid memberId, CancellationToken cancellationToken)
    {
        var history = await context.AuditEvents
            .Where(row => row.SubjectType == WorkOrder.Subject && works.Any(owner => owner.Id == row.SubjectId))
            .Select(row => row.Details).ToListAsync(cancellationToken);
        return history.Select(Read).Any(move => move.FromId == memberId || move.ToId == memberId);
    }
}

/// <summary>Decides who does the work.</summary>
public sealed class AssignmentService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, WorkOrderService workOrders,
    AssignmentRules rules, WorkTimer timer, IdempotencyGuard idempotency, EventRecorder events,
    SlaClock slaClock, BookingKeeper bookings, Notifier notifier)
{
    /// <summary>The people who can be given work in a facility, by name. With a type, only those who may do that type.</summary>
    public Task<Page<PersonItem>> ListAssigneesAsync(
        ActiveSession active, Guid facilityId, Guid? workTypeId, string? search, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var rows = rules.TechniciansOf(facilityId, new(workTypeId, null)).Join(
                context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                (member, profile) => new { member.Id, profile.DisplayName });
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.DisplayName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(row => row.DisplayName, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new PersonItem(row.Id, row.DisplayName, true)).ToListAsync(token);
            return new Page<PersonItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> AssignAsync(
        ActiveSession active, Guid id, AssignmentChange change, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        AssignAsync(active, id, change, key, location, (_, _) => Task.CompletedTask, cancellationToken);

    /// <param name="check">Refuses the work for a reason of the caller, or adds to the change.</param>
    /// <param name="holdsGrants">Shares the organization first, so that nobody is cleared before the end.</param>
    internal Task<WorkOrderDetails> AssignAsync(
        ActiveSession active, Guid id, AssignmentChange change, WriteKey? key, string location,
        Func<WorkOrder, CancellationToken, Task> check, CancellationToken cancellationToken, bool holdsGrants = false)
    {
        ArgumentNullException.ThrowIfNull(change);
        return workOrders.ChangeAsync(active, id, change.Version, WorkOrderAction.Assign, key, location, async (row, token) =>
        {
            await check(row, token);
            await rules.RequireAsync(
                new Assignment(change.AssigneeId, change.TeamId, change.DepartmentId), row.FacilityId, WorkKind.Of(row), token);
            var move = new AssignmentRecord(null, null);
            if (change.AssigneeId != row.AssigneeId)
            {
                move = new AssignmentRecord(row.AssigneeId, change.AssigneeId);
                // The new person has not seen the work yet. Whoever keeps it goes on where they are.
                row.AssigneeId = change.AssigneeId;
                row.Status = WorkOrderRules.StatusFor(change.AssigneeId);
                await timer.StopAsync(id, token);
                if (change.AssigneeId is null)
                {
                    await bookings.LeaveByHandAsync(row, token);
                }

                await notifier.NotifyAssigneeAsync(row, NotificationKind.Assigned, active.UserId, token);
            }

            row.TeamId = change.TeamId;
            row.DepartmentId = change.DepartmentId;
            events.Audit("work_order.assigned", WorkOrder.Subject, id, active.UserId, move);
        }, cancellationToken, holdsGrants: holdsGrants);
    }

    /// <summary>A technician takes open work out of a queue. Of two at the same time only one gets it.</summary>
    public Task<WorkOrderDetails> ClaimAsync(
        ActiveSession active, Guid id, WorkOrderClaim claim, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(claim);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await context.LockWorkOrderAsync(id, token);

            // Not through the list of visible work: whoever comes second no longer sees it, and has to learn why.
            var own = await context.Memberships.Where(member => member.UserId == active.UserId)
                .Select(member => member.Id).SingleAsync(token);
            var row = await reader.InQueuesOf(active.UserId, own).SingleOrDefaultAsync(work => work.Id == id, token);
            if (row is null || !AssignmentRules.IsTechnician(grants, row.FacilityId))
            {
                await reader.FindAsync(grants, active.UserId, id, token);
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            if (!WorkOrderRules.Allows(row.Status, WorkOrderAction.Claim))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            if (row.Version != claim.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            row.AssigneeId = own;
            row.Status = WorkOrderRules.StatusFor(own);
            await slaClock.FollowAsync(row, token);
            await bookings.FollowAsync(row, token);
            row.Version++;
            events.Audit("work_order.claimed", WorkOrder.Subject, id, active.UserId, new AssignmentRecord(null, own));
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }
}
