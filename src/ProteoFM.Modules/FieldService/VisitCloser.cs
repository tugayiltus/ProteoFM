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
}
