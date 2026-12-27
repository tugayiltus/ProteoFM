using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;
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

/// <summary>The end of a visit by a planner, for somebody who is gone or cannot do it.</summary>
/// <param name="Version">The version of the visit that the planner has seen.</param>
/// <param name="Reason">It is shown together with the name of the planner.</param>
public sealed record VisitClosure([property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <summary>Plans visits and records the arrival and the end. The state of the work never changes by the last two.</summary>
public sealed class VisitService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, BookingService bookings,
    BookingKeeper keeper, VisitReader visits, VisitCloser closer, PersonTimeReader times, FieldRuleGate fieldRules,
    PermitGate permits, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    /// <summary>How far the clock of a device may run ahead. A position from later on is not kept.</summary>
    private static readonly TimeSpan MostClockLead = TimeSpan.FromMinutes(5);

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
            // Ended time gets its cost here, so a rate that is just being added has to be visible first.
            await context.ShareTenantAsync(active.TenantId, token);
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
        return ChangeAsync(active, id, arrival.Version, key, location, async (row, token) =>
        {
            if (row.Visit.ArrivedAt is not null)
            {
                throw VisitRefusals.Refuse(VisitRefusals.HasArrived);
            }

            if (row.Booking.ReleasedAt is not null)
            {
                throw VisitRefusals.Refuse(VisitRefusals.IsCancelled);
            }

            if (row.Now < row.DayBegin)
            {
                throw VisitRefusals.Refuse(VisitRefusals.TooEarly);
            }

            // The keeper gives back only time that has not ended, so a late arrival of a former technician is refused here.
            if (!AssignmentRules.IsTechnician(row.Grants, row.Work.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            // The booking outlasts a new limit, but nobody begins work of a type that they may not have.
            await context.RequireWorkTypeAsync(active.UserId, row.Work.WorkTypeId, token);
            await permits.RequireAsync(row.Work, active.UserId, token);
            await fieldRules.RequireArrivalAsync(row.Work, active.UserId, token);
            row.Visit.ArrivedAt = row.Now;
            Keep(row, VisitStep.Arrive, arrival.Position);
            Record("work_order.visit_arrived", row.Booking, row.Visit, active.UserId);
        }, cancellationToken);
    }

    /// <summary>
    /// The person leaves. It works also when the work was delivered or given to somebody else in the meantime. Whether
    /// the work is done is decided by its own steps, its field rules and its review.
    /// </summary>
    public Task<VisitItem> FinishAsync(
        ActiveSession active, Guid id, VisitEnd end, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(end);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", end.Note, Lengths.Comment);
        Check(end.Position, errors);
        return ChangeAsync(active, id, end.Version, key, location, (row, _) =>
        {
            RequireRunning(row.Visit);
            row.Visit.FinishedAt = row.Now;
            row.Visit.Note = string.IsNullOrWhiteSpace(end.Note) ? null : end.Note.Trim();
            Keep(row, VisitStep.Finish, end.Position);
            if (row.Booking.ReleasedAt is null)
            {
                // The work allows one booking that counts, so that the next visit can be planned now.
                keeper.Release(row.Booking);
            }

            Record("work_order.visit_finished", row.Booking, row.Visit, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// A planner of the site ends a visit that has begun, for example of somebody who does not work here any more. When the
    /// person left stays unknown.
    /// </summary>
    public Task<VisitItem> CloseAsync(
        ActiveSession active, Guid id, VisitClosure closure, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(closure);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", closure.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, closure.Version, key, location, async (row, token) =>
        {
            RequireRunning(row.Visit);
            // Nothing new is written about a person who was cleared.
            var neutral = await PersonalDataClearing.FindNeutralWordsAsync(context, row.Booking.MembershipId, token);
            closer.Close(
                row.Visit, row.Booking, VisitClosing.ByPlanner, active.UserId, neutral ?? closure.Reason.Trim());
        }, cancellationToken, isByPlanner: true);
    }

    private static void RequireRunning(Visit visit)
    {
        if (visit.ClosedAt is not null)
        {
            throw VisitRefusals.Refuse(VisitRefusals.IsClosed);
        }

        if (visit.FinishedAt is not null)
        {
            throw VisitRefusals.Refuse(VisitRefusals.HasFinished);
        }

        if (visit.ArrivedAt is null)
        {
            throw VisitRefusals.Refuse(VisitRefusals.NotArrived);
        }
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

    /// <param name="isByPlanner">True for a step of the planners of the site. The others belong to the person of the visit.</param>
    private Task<VisitItem> ChangeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<OpenVisit, CancellationToken, Task> change, CancellationToken cancellationToken, bool isByPlanner = false)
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
            var work = await context.WorkOrders.SingleAsync(row => row.Id == workOrderId, token);
            var mayChange = isByPlanner
                ? AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId)
                : await visits.OwnBookings(active.UserId).AnyAsync(row => row.Id == booking.Id, token);
            if (!mayChange)
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            if (visit.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            var zone = await times.ZoneOfAsync(work.FacilityId, token);
            var on = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(booking.StartsAt, zone).DateTime);
            await change(
                new OpenVisit(visit, booking, work, grants, WorkingTime.ToUtc(on, 0, zone), clock.GetUtcNow()), token);
            visit.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await visits.DescribeAsync(visit, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The work order of a visit that the person may know of: an own one, or one of visible work.</summary>
    private async Task<Guid> FindWorkOrderAsync(
        Guid userId, IReadOnlyCollection<AccessGrant> grants, Guid id, CancellationToken cancellationToken)
    {
        var seen = works.VisibleOrNone(grants, userId);
        var own = visits.OwnBookings(userId);
        return await context.Visits.Where(row => row.Id == id)
            .Join(
                context.Bookings.Where(row => own.Any(mine => mine.Id == row.Id)
                    || seen.Any(work => work.Id == row.WorkOrderId)),
                visit => visit.BookingId, booking => booking.Id, (_, booking) => (Guid?)booking.WorkOrderId)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
    }

    /// <summary>
    /// Keeps the position of this action. One from before the day of the visit or from the future says nothing about the
    /// action and is left out, and the action counts all the same. A small lead of the clock makes no position younger.
    /// </summary>
    private void Keep(OpenVisit row, VisitStep step, ActionPosition? position)
    {
        var (visit, now) = (row.Visit, row.Now);
        if (position is null || position.MeasuredAt < row.DayBegin || position.MeasuredAt > now + MostClockLead)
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

    /// <param name="DayBegin">When the day of the booking begins at the site. Nobody arrives before it.</param>
    private sealed record OpenVisit(
        Visit Visit, Booking Booking, WorkOrder Work, IReadOnlyCollection<AccessGrant> Grants, DateTimeOffset DayBegin,
        DateTimeOffset Now);
}
