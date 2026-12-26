using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>Keeps the bookings in step with the work. Comes with every change of the state or of the person.</summary>
public sealed class BookingKeeper(ProteoDbContext context, TimeProvider clock)
{
    /// <summary>
    /// Gives the time back when the work is no longer to be done by that person, for example when it is postponed,
    /// cancelled or delivered. Forgets why nobody was found as soon as somebody has the work.
    /// </summary>
    internal async Task FollowAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        if (work.AssigneeId is not null)
        {
            await ForgetCheckAsync(work.Id, cancellationToken);
        }

        var booking = await context.Bookings
            .SingleOrDefaultAsync(row => row.WorkOrderId == work.Id && row.ReleasedAt == null, cancellationToken);
        if (booking is not null
            && (booking.MembershipId != work.AssigneeId || !WorkOrderRules.Allows(work.Status, WorkOrderAction.Assign)))
        {
            Release(booking);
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
