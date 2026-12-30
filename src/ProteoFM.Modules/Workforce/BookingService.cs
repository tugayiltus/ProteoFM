using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <param name="WorkOrderVersion">The version of the work that the planner has seen.</param>
/// <param name="MembershipId">Who gets the work and the time.</param>
/// <param name="Minutes">Left out: the estimate of the work.</param>
public sealed record NewBooking(
    Guid WorkOrderId, [property: JsonRequired] int WorkOrderVersion, Guid MembershipId, DateTimeOffset StartsAt,
    int? Minutes);

/// <param name="Version">The version of the booking that the planner has seen.</param>
/// <param name="Minutes">Left out: as long as before.</param>
public sealed record BookingMove(
    [property: JsonRequired] int Version, Guid MembershipId, DateTimeOffset StartsAt, int? Minutes);

/// <param name="Version">The version of the booking that the planner has seen.</param>
/// <param name="TeamId">The team of the next shift. Left out: the queue of the work stays.</param>
/// <param name="Note">What the next person has to know.</param>
public sealed record BookingHandover(
    [property: JsonRequired] int Version, Guid MembershipId, DateTimeOffset StartsAt, int? Minutes, Guid? TeamId,
    string Reason, string? Note);

public sealed record BookingRelease([property: JsonRequired] int Version);

/// <param name="WorkOrderVersion">The version of the work after the change.</param>
public sealed record BookingItem(
    Guid Id, Guid WorkOrderId, int WorkOrderVersion, Guid MembershipId, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    Guid ShiftId, DateOnly ShiftOn, bool IsAutomatic, bool IsReleased, int Version);

/// <param name="Refusal">Why the booking would be refused, as an error code, or null.</param>
/// <param name="Source">The shift that the work leaves, before the change. Null when it has no booking.</param>
/// <param name="SourceAfter">The same shift after the change.</param>
/// <param name="Target">The shift that takes the work, before the change. Null when no shift holds the time.</param>
/// <param name="TargetAfter">The same shift after the change.</param>
public sealed record BookingPreview(
    string? Refusal, DateTimeOffset StartsAt, DateTimeOffset EndsAt, ShiftLoad? Source, ShiftLoad? SourceAfter,
    ShiftLoad? Target, ShiftLoad? TargetAfter);

public sealed record BookingQuestion(Guid WorkOrderId, Guid MembershipId, DateTimeOffset StartsAt, int? Minutes);

public sealed record ShiftHandoverItem(
    Guid Id, string? FromName, string? ToName, DateTimeOffset FromStartsAt, DateTimeOffset ToStartsAt, string Reason,
    string? Note, string? ActorName, DateTimeOffset CreatedAt);

/// <summary>
/// Books the time of people for work, moves it and hands it to another shift. A move and a handover do not change the
/// state of work that a person already has (ADR-0052).
/// </summary>
public sealed class BookingService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, AssignmentRules assignments,
    BookingRules rules, BookingKeeper keeper, PersonTimeReader times, PersonDirectory people, WorkTimer timer,
    SlaClock slaClock, Notifier notifier, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<BookingItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var booking = await FindAsync(id, token);
            var work = await FindWorkAsync(active, grants, booking.WorkOrderId, token);
            return Describe(booking, work);
        }, cancellationToken);
    }

    public Task<BookingItem> BookAsync(
        ActiveSession active, NewBooking request, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        BookAsync(active, request, key, collection, (_, _) => Task.CompletedTask, cancellationToken);

    /// <param name="check">Refuses the work for a reason of the caller. Runs after the locks.</param>
    internal Task<BookingItem> BookAsync(
        ActiveSession active, NewBooking request, WriteKey? key, string collection,
        Func<WorkOrder, CancellationToken, Task> check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            // Ended time gets its cost here, so a rate that is just being added has to be visible first.
            await context.ShareTenantAsync(active.TenantId, token);
            await context.LockWorkOrderAsync(request.WorkOrderId, token);
            var work = await FindWorkAsync(active, grants, request.WorkOrderId, token);
            RequireChange(work, request.WorkOrderVersion);
            await check(work, token);
            var booking = await PlaceAsync(work, request, active.UserId, token);
            return await SaveAsync(booking, work, key, collection, token);
        }, cancellationToken);
    }

    /// <summary>Refuses work that is not to be done any more, and work that the planner has not seen as it is now.</summary>
    internal static void RequireChange(WorkOrder work, int seenVersion)
    {
        RequireOpen(work);
        RequireVersion(work.Version, seenVersion);
    }

    internal TimeSlot SlotOf(WorkOrder work, NewBooking request) =>
        rules.SlotOf(work, request.StartsAt, request.Minutes);

    /// <summary>
    /// Adds the booking and gives the work to its person. The caller has locked and checked the work, and saves.
    /// </summary>
    internal async Task<Booking> PlaceAsync(
        WorkOrder work, NewBooking request, Guid actorUserId, CancellationToken cancellationToken)
    {
        if (await context.Bookings.AnyAsync(
            row => row.WorkOrderId == work.Id && row.ReleasedAt == null, cancellationToken))
        {
            throw ScheduleRefusals.Refuse(ScheduleRefusals.AlreadyBooked);
        }

        var slot = SlotOf(work, request);
        var shift = await RequireSlotAsync(work, request.MembershipId, slot, null, cancellationToken);
        var booking = NewRow(work, request.MembershipId, slot, shift, actorUserId);
        context.Add(booking);
        var move = await GiveAsync(work, request.MembershipId, actorUserId, cancellationToken, isFirst: true);
        await keeper.FollowAsync(work, cancellationToken);
        Record("work_order.scheduled", work, booking, move, actorUserId);
        return booking;
    }

    /// <summary>Gives the work another time, another person or both. Of two moves at the same moment the first stays.</summary>
    public Task<BookingItem> MoveAsync(
        ActiveSession active, Guid id, BookingMove change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        return ChangeAsync(active, id, change.Version, key, collection, async (booking, work, token) =>
        {
            RequireOpen(work);
            await RequireNobodyThereAsync(booking, token);
            var slot = rules.SlotOf(work, change.StartsAt, change.Minutes ?? LengthOf(booking));
            var shift = await RequireSlotAsync(work, change.MembershipId, slot, booking.Id, token);
            booking.MembershipId = change.MembershipId;
            booking.StartsAt = slot.StartsAt;
            booking.EndsAt = slot.EndsAt;
            booking.ShiftId = shift.Shift.Id;
            booking.ShiftOn = shift.On;
            booking.IsAutomatic = false;
            booking.Version++;
            var move = await GiveAsync(work, change.MembershipId, active.UserId, token);
            Record("work_order.booking_moved", work, booking, move, active.UserId);
            return booking;
        }, cancellationToken);
    }

    /// <summary>Hands the work to another shift. The former booking stays as a record, together with the reason.</summary>
    public Task<BookingItem> HandOverAsync(
        ActiveSession active, Guid id, BookingHandover change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", change.Reason, Lengths.Reason);
        errors.CheckOptionalText("note", change.Note, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, change.Version, key, collection, async (booking, work, token) =>
        {
            RequireOpen(work);
            await RequireNobodyThereAsync(booking, token);
            await RequireTeamAsync(work, change, token);
            var slot = rules.SlotOf(work, change.StartsAt, change.Minutes ?? LengthOf(booking));
            var shift = await RequireSlotAsync(work, change.MembershipId, slot, booking.Id, token);
            if (shift.Shift.Id == booking.ShiftId && shift.On == booking.ShiftOn)
            {
                throw ScheduleRefusals.Refuse(ScheduleRefusals.SameShift);
            }

            // Nothing new is written about a person who was cleared.
            var neutral = await PersonalDataClearing.FindNeutralWordsAsync(context, booking.MembershipId, token);
            // The database allows one booking that counts for each piece of work, so the former one ends first.
            keeper.Release(booking);
            await context.SaveOrRejectAsync("version.conflict", token);
            var next = NewRow(work, change.MembershipId, slot, shift, active.UserId);
            context.Add(next);
            await TakeVisitAlongAsync(booking, next, token);
            context.Add(new ShiftHandover
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                WorkOrderId = work.Id,
                FromBookingId = booking.Id,
                ToBookingId = next.Id,
                FromMembershipId = booking.MembershipId,
                ToMembershipId = next.MembershipId,
                Reason = neutral ?? change.Reason.Trim(),
                Note = neutral is not null || string.IsNullOrWhiteSpace(change.Note) ? null : change.Note.Trim(),
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            });
            var isQueueChanged = change.TeamId is not null && change.TeamId != work.TeamId;
            if (isQueueChanged)
            {
                work.TeamId = change.TeamId;
                work.DepartmentId = null;
            }

            var move = await GiveAsync(work, change.MembershipId, active.UserId, token, isQueueChanged);
            Record("work_order.handed_over", work, next, move, active.UserId);
            return next;
        }, cancellationToken);
    }

    /// <summary>Takes the time back. The person keeps the work.</summary>
    public Task<BookingItem> ReleaseAsync(
        ActiveSession active, Guid id, BookingRelease change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        return ChangeAsync(active, id, change.Version, key, collection, async (booking, work, token) =>
        {
            await RequireNobodyThereAsync(booking, token);
            keeper.Release(booking);
            Record("work_order.unscheduled", work, booking, new AssignmentRecord(null, null), active.UserId);
            return booking;
        }, cancellationToken);
    }

    /// <summary>Says what a booking, a move or a handover would do. Changes nothing.</summary>
    public Task<BookingPreview> PreviewAsync(
        ActiveSession active, BookingQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(question);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await FindWorkAsync(active, grants, question.WorkOrderId, token);
            RequireOpen(work);
            var booking = await context.Bookings.AsNoTracking()
                .SingleOrDefaultAsync(row => row.WorkOrderId == work.Id && row.ReleasedAt == null, token);
            var slot = rules.SlotOf(
                work, question.StartsAt, question.Minutes ?? (booking is null ? null : LengthOf(booking)));
            var check = await rules.CheckAsync(work, question.MembershipId, slot, booking?.Id, token);
            var now = clock.GetUtcNow();

            var (source, sourceAfter) = await ReadSourceAsync(booking, work, question.MembershipId, slot, now, token);
            // Within one shift the booking still stands in the load before the change.
            var isSameShift = source is not null && booking!.MembershipId == question.MembershipId
                && check.Shift?.Shift.Id == source.ShiftId && check.Shift.On == source.On;
            return new BookingPreview(
                check.Refusal, slot.StartsAt, slot.EndsAt, source, sourceAfter,
                isSameShift ? source : check.Shift is { } before ? check.Time.LoadOf(before, now) : null,
                check.Shift is { } after ? check.Time.With(slot).LoadOf(after, now) : null);
        }, cancellationToken);
    }

    /// <summary>The handovers of one piece of work, the newest first.</summary>
    public Task<IReadOnlyList<ShiftHandoverItem>> ReadHandoversAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync<IReadOnlyList<ShiftHandoverItem>>(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            var rows = await context.ShiftHandovers.AsNoTracking().Where(row => row.WorkOrderId == work.Id)
                .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Select(row => new
                {
                    Row = row,
                    From = context.Bookings.Where(booking => booking.Id == row.FromBookingId)
                        .Select(booking => booking.StartsAt).First(),
                    To = context.Bookings.Where(booking => booking.Id == row.ToBookingId)
                        .Select(booking => booking.StartsAt).First(),
                    Actor = context.MemberProfiles.Where(profile => profile.UserId == row.CreatedBy)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                })
                .ToListAsync(token);
            var ids = rows.SelectMany(row => new[] { row.Row.FromMembershipId, row.Row.ToMembershipId }).Distinct();
            var names = (await people.ReadAsync([.. ids], token)).ToDictionary(person => person.Id, person => person.Name);
            return [.. rows.Select(row => new ShiftHandoverItem(
                row.Row.Id, names.GetValueOrDefault(row.Row.FromMembershipId),
                names.GetValueOrDefault(row.Row.ToMembershipId), row.From, row.To, row.Row.Reason, row.Row.Note,
                row.Actor, row.Row.CreatedAt))];
        }, cancellationToken);
    }

    private static int LengthOf(Booking booking) => (int)(booking.EndsAt - booking.StartsAt).TotalMinutes;

    private static BookingItem Describe(Booking row, WorkOrder work) => new(
        row.Id, row.WorkOrderId, work.Version, row.MembershipId, row.StartsAt, row.EndsAt, row.ShiftId, row.ShiftOn,
        row.IsAutomatic, row.ReleasedAt is not null, row.Version);

    private static void RequireVersion(int present, int seen)
    {
        if (present != seen)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }

    private static void RequireOpen(WorkOrder work)
    {
        WorkOrderRefusals.RefuseSample(work);
        if (!WorkOrderRules.Allows(work.Status, WorkOrderAction.Assign))
        {
            throw WorkOrderRefusals.WrongStatus();
        }
    }

    private async Task<(ShiftLoad? Before, ShiftLoad? After)> ReadSourceAsync(
        Booking? booking, WorkOrder work, Guid nextMembershipId, TimeSlot slot, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (booking is null)
        {
            return (null, null);
        }

        var zone = await times.ZoneOfAsync(work.FacilityId, cancellationToken);
        var time = (await times.ReadAsync(
            work.FacilityId, [booking.MembershipId], booking.ShiftOn, booking.ShiftOn, zone, cancellationToken))
            [booking.MembershipId];
        // The shift can be out of use since then.
        if (time.Shifts.FirstOrDefault(row => row.Shift.Id == booking.ShiftId) is not { } shift)
        {
            return (null, null);
        }

        var rest = time.Without(booking.Id);
        return (time.LoadOf(shift, now),
            (booking.MembershipId == nextMembershipId ? rest.With(slot) : rest).LoadOf(shift, now));
    }

    private async Task<Booking> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.Bookings.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    /// <summary>The work, when the person sees it and plans the work of its site.</summary>
    internal async Task<WorkOrder> FindWorkAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, CancellationToken cancellationToken)
    {
        var work = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        return AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId)
            ? work
            : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
    }

    private Task<BookingItem> ChangeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        Func<Booking, WorkOrder, CancellationToken, Task<Booking>> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var workOrderId = await context.Bookings.Where(row => row.Id == id)
                .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            // Ended time gets its cost here, so a rate that is just being added has to be visible first.
            await context.ShareTenantAsync(active.TenantId, token);
            await context.LockWorkOrderAsync(workOrderId, token);
            var work = await FindWorkAsync(active, grants, workOrderId, token);
            // Read after the lock, so that a parallel move is visible here.
            var booking = await FindAsync(id, token);
            RequireVersion(booking.Version, version);
            if (booking.ReleasedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            return await SaveAsync(await change(booking, work, token), work, key, collection, token);
        }, cancellationToken);
    }

    /// <summary>Once somebody has arrived, the time and the person of the visit are a record.</summary>
    private async Task RequireNobodyThereAsync(Booking booking, CancellationToken cancellationToken)
    {
        if (await context.Visits.AnyAsync(
            row => row.BookingId == booking.Id && row.ArrivedAt != null, cancellationToken))
        {
            throw VisitRefusals.Refuse(VisitRefusals.HasArrived);
        }
    }

    /// <summary>The visit that nobody has begun goes to the next shift. A begun one has refused the handover before.</summary>
    private async Task TakeVisitAlongAsync(Booking from, Booking to, CancellationToken cancellationToken)
    {
        var visit = await context.Visits.SingleOrDefaultAsync(
            row => row.BookingId == from.Id && row.ArrivedAt == null, cancellationToken);
        if (visit is not null)
        {
            visit.BookingId = to.Id;
            visit.Version++;
        }
    }

    private async Task<BookingItem> SaveAsync(
        Booking booking, WorkOrder work, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        idempotency.Complete(key, $"{collection}/{booking.Id}");
        await context.SaveOrRejectAsync(ScheduleRefusals.AlreadyBooked, cancellationToken);
        return Describe(booking, work);
    }

    private async Task<ShiftOccurrence> RequireSlotAsync(
        WorkOrder work, Guid membershipId, TimeSlot slot, Guid? ownBookingId, CancellationToken cancellationToken)
    {
        await rules.HoldPersonAsync(membershipId, cancellationToken);
        var check = await rules.CheckAsync(work, membershipId, slot, ownBookingId, cancellationToken);
        return check.Refusal is { } code ? throw ScheduleRefusals.Refuse(code) : check.Shift!;
    }

    /// <summary>The next person has to stand in the queue that holds the work after the handover.</summary>
    private async Task RequireTeamAsync(WorkOrder work, BookingHandover change, CancellationToken cancellationToken)
    {
        if (change.TeamId is not null)
        {
            await assignments.RequireAsync(
                new Assignment(null, change.TeamId, null), work.FacilityId, WorkKind.Of(work), cancellationToken);
        }

        var teamId = change.TeamId ?? work.TeamId;
        var departmentId = change.TeamId is null ? work.DepartmentId : null;
        if ((teamId is not null && !await context.TeamMembers.AnyAsync(
                row => row.TeamId == teamId && row.MembershipId == change.MembershipId, cancellationToken))
            || (departmentId is not null && !await context.DepartmentMembers.AnyAsync(
                row => row.DepartmentId == departmentId && row.MembershipId == change.MembershipId, cancellationToken)))
        {
            throw ScheduleRefusals.Refuse(ScheduleRefusals.WrongTeam);
        }
    }

    private Booking NewRow(WorkOrder work, Guid membershipId, TimeSlot slot, ShiftOccurrence shift, Guid actorUserId) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = work.TenantId,
            WorkOrderId = work.Id,
            MembershipId = membershipId,
            StartsAt = slot.StartsAt,
            EndsAt = slot.EndsAt,
            ShiftId = shift.Shift.Id,
            ShiftOn = shift.On,
            IsAutomatic = false,
            CreatedBy = actorUserId,
            CreatedAt = clock.GetUtcNow(),
        };

    /// <summary>
    /// Gives the work to the person of the booking and tells them. The first booking is an assignment like every other:
    /// the new person has not seen the work yet. After a move or a handover only open work gets another state.
    /// </summary>
    private async Task<AssignmentRecord> GiveAsync(
        WorkOrder work, Guid membershipId, Guid actorUserId, CancellationToken cancellationToken,
        bool isQueueChanged = false, bool isFirst = false)
    {
        var move = new AssignmentRecord(null, null);
        if (work.AssigneeId != membershipId)
        {
            move = new AssignmentRecord(work.AssigneeId, membershipId);
            work.AssigneeId = membershipId;
            work.Status = isFirst || work.Status is WorkOrderStatus.Open ? WorkOrderRules.StatusFor(membershipId) : work.Status;
            await timer.StopAsync(work.Id, cancellationToken);
            await notifier.NotifyAssigneeAsync(work, NotificationKind.Assigned, actorUserId, cancellationToken);
            await slaClock.FollowAsync(work, cancellationToken);
        }

        work.Version += move.ToId is not null || isQueueChanged ? 1 : 0;
        return move;
    }

    private void Record(string action, WorkOrder work, Booking booking, AssignmentRecord move, Guid actorUserId) =>
        events.Audit(action, WorkOrder.Subject, work.Id, actorUserId, new
        {
            move.FromId,
            move.ToId,
            BookingId = booking.Id,
            booking.StartsAt,
            booking.EndsAt,
        });
}
