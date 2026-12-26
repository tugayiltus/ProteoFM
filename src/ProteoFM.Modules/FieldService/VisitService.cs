using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.FieldService;

/// <summary>The position of the device for one action. Sending it is the consent for this action only.</summary>
/// <param name="AccuracyMeters">How exact the device calls it.</param>
/// <param name="MeasuredAt">When the device measured it.</param>
public sealed record ActionPosition(
    [property: JsonRequired] double Latitude, [property: JsonRequired] double Longitude, double? AccuracyMeters,
    [property: JsonRequired] DateTimeOffset MeasuredAt);

/// <param name="Version">The version of the visit that the person has seen.</param>
/// <param name="Position">Left out when the person does not allow it. The arrival counts all the same.</param>
public sealed record VisitArrival([property: JsonRequired] int Version, ActionPosition? Position);

/// <param name="Version">The version of the visit that the person has seen.</param>
/// <param name="Note">What was done or seen there. It does not deliver the work.</param>
/// <param name="Position">Left out when the person does not allow it.</param>
public sealed record VisitEnd([property: JsonRequired] int Version, string? Note, ActionPosition? Position);

/// <summary>Plans visits and records the arrival and the end. The state of the work never changes by the last two.</summary>
public sealed class VisitService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, BookingService bookings,
    BookingKeeper keeper, VisitReader visits, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    /// <summary>
    /// Books the time and plans the visit in one step. Work that already has exactly this booking keeps it.
    /// </summary>
    public Task<VisitItem> PlanAsync(
        ActiveSession active, NewBooking request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await context.LockWorkOrderAsync(request.WorkOrderId, token);
            var work = await bookings.FindWorkAsync(active, grants, request.WorkOrderId, token);
            BookingService.RequireChange(work, request.WorkOrderVersion);
            var present = await context.Bookings.SingleOrDefaultAsync(
                row => row.WorkOrderId == work.Id && row.ReleasedAt == null, token);
            if (present is not null && await context.Visits.AnyAsync(row => row.BookingId == present.Id, token))
            {
                throw VisitRefusals.Refuse(VisitRefusals.AlreadyPlanned);
            }

            var slot = bookings.SlotOf(work, request);
            var isSame = present?.MembershipId == request.MembershipId && present.StartsAt == slot.StartsAt
                && present.EndsAt == slot.EndsAt;
            var booking = isSame ? present! : await bookings.PlaceAsync(work, request, active.UserId, token);
            var visit = new Visit
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                BookingId = booking.Id,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(visit);
            Record("work_order.visit_planned", booking, visit, active.UserId);
            idempotency.Complete(key, $"{collection}/{visit.Id}");
            await context.SaveOrRejectAsync(ScheduleRefusals.AlreadyBooked, token);
            return await visits.DescribeAsync(visit, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The person of the visit is there. The work does not start by that.</summary>
    public Task<VisitItem> ArriveAsync(
        ActiveSession active, Guid id, VisitArrival arrival, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        Check(arrival.Position, []);
        return ChangeAsync(active, id, arrival.Version, key, location, (visit, booking, now) =>
        {
            if (visit.ArrivedAt is not null)
            {
                throw VisitRefusals.Refuse(VisitRefusals.HasArrived);
            }

            if (booking.ReleasedAt is not null)
            {
                throw VisitRefusals.Refuse(VisitRefusals.IsCancelled);
            }

            visit.ArrivedAt = now;
            Keep(visit, VisitStep.Arrive, arrival.Position, now);
            Record("work_order.visit_arrived", booking, visit, active.UserId);
        }, cancellationToken, isForTechnician: true);
    }

    /// <summary>
    /// The person leaves. It works also when the work was delivered or given to somebody else in the meantime. Whether
    /// the work is done is decided by its own steps and its review.
    /// </summary>
    public Task<VisitItem> FinishAsync(
        ActiveSession active, Guid id, VisitEnd end, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(end);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", end.Note, Lengths.Comment);
        Check(end.Position, errors);
        return ChangeAsync(active, id, end.Version, key, location, (visit, booking, now) =>
        {
            if (visit.FinishedAt is not null)
            {
                throw VisitRefusals.Refuse(VisitRefusals.HasFinished);
            }

            if (visit.ArrivedAt is null)
            {
                throw VisitRefusals.Refuse(VisitRefusals.NotArrived);
            }

            visit.FinishedAt = now;
            visit.Note = string.IsNullOrWhiteSpace(end.Note) ? null : end.Note.Trim();
            Keep(visit, VisitStep.Finish, end.Position, now);
            if (booking.ReleasedAt is null)
            {
                // The work allows one booking that counts, so that the next visit can be planned now.
                keeper.Release(booking);
            }

            Record("work_order.visit_finished", booking, visit, active.UserId);
        }, cancellationToken);
    }

    private static void Check(ActionPosition? position, Dictionary<string, string[]> errors)
    {
        if (position is not null
            && (!new MapPoint(position.Latitude, position.Longitude).IsOnEarth || position.AccuracyMeters < 0))
        {
            errors["position"] = [VisitRefusals.WrongPosition];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <param name="isForTechnician">
    /// True when the person still has to be a technician of the site. The keeper gives back only time that has not ended,
    /// so a late arrival is refused here.
    /// </param>
    private Task<VisitItem> ChangeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Action<Visit, Booking, DateTimeOffset> change, CancellationToken cancellationToken, bool isForTechnician = false)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var workOrderId = await FindWorkOrderAsync(active.UserId, grants, id, token);
            await context.LockWorkOrderAsync(workOrderId, token);
            // Read after the lock, so that a parallel handover is visible here.
            var visit = await context.Visits.SingleAsync(row => row.Id == id, token);
            var booking = await context.Bookings.SingleAsync(row => row.Id == visit.BookingId, token);
            if (!await visits.OwnBookings(active.UserId).AnyAsync(row => row.Id == booking.Id, token))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            if (visit.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            change(visit, booking, clock.GetUtcNow());
            if (isForTechnician && !AssignmentRules.IsTechnician(
                grants, await context.WorkOrders.Where(row => row.Id == workOrderId).Select(row => row.FacilityId)
                    .SingleAsync(token)))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            visit.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await visits.DescribeAsync(visit, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The work order of a visit that the person may know of: an own one, or one of visible work.</summary>
    private async Task<Guid> FindWorkOrderAsync(
        Guid userId, IReadOnlyCollection<Grant> grants, Guid id, CancellationToken cancellationToken)
    {
        var seen = works.Visible(grants, userId);
        var own = visits.OwnBookings(userId);
        return await context.Visits.Where(row => row.Id == id)
            .Join(
                context.Bookings.Where(row => own.Any(mine => mine.Id == row.Id)
                    || seen.Any(work => work.Id == row.WorkOrderId)),
                visit => visit.BookingId, booking => booking.Id, (_, booking) => (Guid?)booking.WorkOrderId)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
    }

    /// <summary>Keeps the position of this action. A clock of the device that runs ahead does not make it younger.</summary>
    private void Keep(Visit visit, VisitStep step, ActionPosition? position, DateTimeOffset now)
    {
        if (position is null)
        {
            return;
        }

        context.Add(new VisitPosition
        {
            TenantId = visit.TenantId,
            VisitId = visit.Id,
            Step = step,
            Latitude = position.Latitude,
            Longitude = position.Longitude,
            AccuracyMeters = position.AccuracyMeters,
            MeasuredAt = position.MeasuredAt < now ? position.MeasuredAt.ToUniversalTime() : now,
        });
    }

    private void Record(string action, Booking booking, Visit visit, Guid actorUserId) =>
        events.Audit(action, WorkOrder.Subject, booking.WorkOrderId, actorUserId, new { VisitId = visit.Id });
}
