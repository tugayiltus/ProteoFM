using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.FieldService;

/// <summary>
/// Ends a visit for somebody else. It keeps who did it and why, and invents neither the time when the person left nor a
/// position. The caller has locked the work and saves.
/// </summary>
public sealed class VisitCloser(
    ProteoDbContext context, BookingKeeper keeper, EventRecorder events, TimeProvider clock)
{
    internal void Close(Visit visit, Booking booking, VisitClosing closing, Guid actorUserId, string? reason)
    {
        visit.Close(closing, actorUserId, reason, clock.GetUtcNow());
        if (booking.ReleasedAt is null)
        {
            keeper.Release(booking);
        }

        events.Audit(
            "work_order.visit_closed", WorkOrder.Subject, booking.WorkOrderId, actorUserId, new { VisitId = visit.Id });
    }

    /// <summary>Ends the visit that runs for work which its person may not read any more.</summary>
    internal async Task CloseForeignAsync(Guid workOrderId, Guid actorUserId, CancellationToken cancellationToken)
    {
        var running = await context.Visits.Where(Visit.IsRunning)
            .Join(context.Bookings.Where(row => row.WorkOrderId == workOrderId), visit => visit.BookingId,
                booking => booking.Id, (visit, booking) => new { Visit = visit, Booking = booking })
            .ToListAsync(cancellationToken);
        foreach (var row in running)
        {
            Close(row.Visit, row.Booking, VisitClosing.AccessLost, actorUserId, reason: null);
            row.Visit.Version++;
        }
    }

    /// <summary>
    /// Locks the work of every booking of the person that counts, in the order of the ids. It comes before the lock of the
    /// person, as in every change of a booking, so that nobody waits in a circle.
    /// </summary>
    internal async Task<IReadOnlyList<Guid>> HoldWorkAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        var workIds = await context.Bookings
            .Where(row => row.MembershipId == membershipId && (row.ReleasedAt == null
                || context.Visits.Where(Visit.IsRunning).Any(visit => visit.BookingId == row.Id)))
            .Select(row => row.WorkOrderId).Distinct().OrderBy(id => id).ToListAsync(cancellationToken);
        foreach (var workId in workIds)
        {
            await context.LockWorkOrderAsync(workId, cancellationToken);
        }

        return workIds;
    }

    /// <summary>
    /// Ends the visits that still run for a person whose personal data is cleared, and gives back the time of every other
    /// booking, also when it is over. Otherwise a planner would end or hand them over afterwards with words about that
    /// person.
    /// </summary>
    internal async Task CloseClearedAsync(Guid membershipId, Guid actorUserId, CancellationToken cancellationToken)
    {
        foreach (var workId in await HoldWorkAsync(membershipId, cancellationToken))
        {
            await CloseForeignAsync(workId, actorUserId, cancellationToken);
            // Read after the lock, so that a parallel handover is visible here.
            var bookings = await context.Bookings
                .Where(row => row.WorkOrderId == workId && row.MembershipId == membershipId && row.ReleasedAt == null)
                .ToListAsync(cancellationToken);
            // The visit that was ended just now has given its time back, and nothing is stored yet.
            foreach (var booking in bookings.Where(row => row.ReleasedAt is null))
            {
                keeper.Release(booking);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
