using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>
/// Keeps the bookings in step with the work and with the roles of the people. Comes with every change of the state or of
/// the person.
/// </summary>
public sealed class BookingKeeper(ProteoDbContext context, BookingRules rules, TimeProvider clock) : IMemberAccessObserver
{
    /// <summary>
    /// Gives the time back that has not ended yet, in every site where the person is no longer a technician. The person
    /// keeps the work, and a planner finds it among the work without a time. Whoever is there at the moment keeps the time
    /// until the visit ends.
    /// </summary>
    public async Task AccessChangedAsync(
        Guid userId, IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        var technician = grants.OfType<Grant>().Where(grant => grant.Role == Role.Technician).ToList();
        if (technician.Exists(grant => grant.FacilityId is null))
        {
            return;
        }

        var membershipId = await context.Memberships.Where(member => member.UserId == userId)
            .Select(member => member.Id).SingleAsync(cancellationToken);
        // A booking that is made at the same moment is either visible after this lock or sees the new roles.
        await rules.HoldPersonAsync(membershipId, cancellationToken);
        var sites = technician.ConvertAll(grant => grant.FacilityId);
        var now = clock.GetUtcNow();
        var running = context.Visits.Where(Visit.IsRunning);
        // One statement and not a read before a write: a move at the same moment cannot stop the change of the roles.
        await context.Bookings
            .Where(row => row.MembershipId == membershipId && row.ReleasedAt == null && row.EndsAt > now
                && !running.Any(visit => visit.BookingId == row.Id)
                && context.WorkOrders.Any(work => work.Id == row.WorkOrderId && !sites.Contains(work.FacilityId)))
            .ExecuteUpdateAsync(
                row => row.SetProperty(one => one.ReleasedAt, now).SetProperty(one => one.Version, one => one.Version + 1),
                cancellationToken);
    }

    /// <summary>
    /// Gives the time back when the work is no longer to be done by that person, for example when it is postponed,
    /// cancelled or delivered. Forgets why nobody was found as soon as somebody has the work. While somebody is there, the
    /// work goes to nobody else and is not postponed, and the end of their visit gives the time back.
    /// </summary>
    internal async Task FollowAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        if (work.AssigneeId is not null)
        {
            await ForgetCheckAsync(work.Id, cancellationToken);
        }

        var booking = await context.Bookings
            .SingleOrDefaultAsync(row => row.WorkOrderId == work.Id && row.ReleasedAt == null, cancellationToken);
        var isWithPerson = booking?.MembershipId == work.AssigneeId;
        // A visit that was ended in this step has given its time back already, and nothing is stored yet.
        if (booking is not { ReleasedAt: null }
            || (isWithPerson && WorkOrderRules.Allows(work.Status, WorkOrderAction.Assign)))
        {
            return;
        }

        if (!await context.Visits.Where(Visit.IsRunning).AnyAsync(row => row.BookingId == booking.Id, cancellationToken))
        {
            Release(booking);
        }
        else if (!isWithPerson || work.Status is WorkOrderStatus.Postponed)
        {
            throw VisitRefusals.Refuse(VisitRefusals.HasArrived);
        }
    }

    internal void Release(Booking booking)
    {
        booking.ReleasedAt = clock.GetUtcNow();
        booking.Version++;
    }

    /// <summary>A planner took the person away. The assistant does not put another one there.</summary>
    internal async Task LeaveByHandAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        await ForgetCheckAsync(work.Id, cancellationToken);
        context.Add(new AssignmentCheck
        {
            TenantId = work.TenantId,
            WorkOrderId = work.Id,
            Code = ScheduleRefusals.LeftByHand,
            CheckedAt = clock.GetUtcNow(),
        });
    }

    internal Task ForgetCheckAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        context.AssignmentChecks.Where(row => row.WorkOrderId == workOrderId).ExecuteDeleteAsync(cancellationToken);
}
