using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>Whether a person can get work at a time.</summary>
/// <param name="Refusal">One of the codes in <see cref="ScheduleRefusals"/>, or null.</param>
/// <param name="Shift">The shift that holds the time. Null when there is none.</param>
internal sealed record SlotCheck(string? Refusal, ShiftOccurrence? Shift, PersonTime Time);

/// <summary>The fixed conditions for a booking. They are the same for a planner and for the assistant (ADR-0052).</summary>
public sealed class BookingRules(
    ProteoDbContext context, AssignmentRules assignments, PersonTimeReader times, PersonRulesReader persons,
    TimeProvider clock)
{
    /// <summary>No shift is longer than a day, also not when the clock goes back.</summary>
    internal const int LongestBooking = 25 * 60;

    /// <summary>
    /// Makes bookings of one person wait for each other. Comes after the lock of the work, and a transaction holds only
    /// one person, so nobody waits in a circle.
    /// </summary>
    internal Task HoldPersonAsync(Guid membershipId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"booking:{membershipId}"}, 0))", cancellationToken);

    /// <summary>The time of the work from this start on. Without a length the estimate counts.</summary>
    internal TimeSlot SlotOf(WorkOrder work, DateTimeOffset startsAt, int? minutes)
    {
        if (minutes is < 1 or > LongestBooking)
        {
            throw FieldChecks.NotSupported("minutes");
        }

        var length = minutes ?? work.EstimateMinutes
            ?? throw new RejectedException(RejectionKind.Mismatch, ScheduleRefusals.EstimateMissing);
        var now = clock.GetUtcNow();
        // Far away times would leave the calendar.
        if (startsAt < now.AddYears(-1) || startsAt > now.AddYears(2))
        {
            throw FieldChecks.NotSupported("startsAt");
        }

        var start = startsAt.ToUniversalTime();
        start = start.AddTicks(-(start.Ticks % TimeSpan.TicksPerMinute));
        var slot = new TimeSlot(start, start.AddMinutes(length));
        return slot.EndsAt > now ? slot : throw FieldChecks.NotSupported("startsAt");
    }

    /// <summary>The skills that the work needs.</summary>
    internal Task<List<Skill>> SkillsForAsync(IReadOnlyCollection<Guid> workTypeIds, CancellationToken cancellationToken) =>
        context.Skills.AsNoTracking()
            .Where(row => row.IsActive && row.WorkTypeIds.Any(type => workTypeIds.Contains(type)))
            .OrderBy(row => row.Name).ToListAsync(cancellationToken);

    /// <summary>
    /// Goes through the conditions in their order: right, zone, kind of work, skill, qualification, shift, absence, other
    /// work.
    /// </summary>
    /// <param name="ownBookingId">The booking that moves. It does not stand in its own way.</param>
    internal async Task<SlotCheck> CheckAsync(
        WorkOrder work, Guid membershipId, TimeSlot slot, Guid? ownBookingId, CancellationToken cancellationToken)
    {
        var zone = await times.ZoneOfAsync(work.FacilityId, cancellationToken);
        var on = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(slot.StartsAt, zone).DateTime);
        var time = (await times.ReadAsync(
            work.FacilityId, [membershipId], on.AddDays(-1), on, zone, cancellationToken))[membershipId]
            .Without(ownBookingId);
        var shift = time.Shifts.FirstOrDefault(row => row.Time.Contains(slot));
        return new SlotCheck(
            await RefusalOfAsync(work, membershipId, slot, zone, cancellationToken) ?? RefusalOf(time, shift, slot),
            shift, time);
    }

    /// <summary>
    /// Refuses a person who would stand in the list of affected work at once: the place, the kind of work, the skill, the
    /// qualification and the leave count at the moment at which the work is due. The right is checked by the assignment.
    /// </summary>
    internal async Task RequireWithoutTimeAsync(
        WorkOrder work, Guid membershipId, CancellationToken cancellationToken)
    {
        var zone = await times.ZoneOfAsync(work.FacilityId, cancellationToken);
        var slot = DeputyFinder.DueTimeOf(work, clock.GetUtcNow());
        var rules = await persons.ReadAsync(
            work.FacilityId, [membershipId], [work.LocationId], zone, cancellationToken);
        var isAway = await context.Absences.AnyAsync(
            row => row.MembershipId == membershipId && row.StartsAt < slot.EndsAt && row.EndsAt > slot.StartsAt,
            cancellationToken)
            || await context.OutsideAvailabilities.Where(OutsidePlan.IsAway).AnyAsync(
                row => row.MembershipId == membershipId && row.StartsAt < slot.EndsAt && row.EndsAt > slot.StartsAt,
                cancellationToken);
        if ((rules.RefusalOf(work, membershipId, slot) ?? (isAway ? ScheduleRefusals.Absent : null)) is { } refusal)
        {
            throw ScheduleRefusals.Refuse(refusal);
        }
    }

    /// <param name="shift">The shift that holds the time, or null.</param>
    internal static string? RefusalOf(PersonTime time, ShiftOccurrence? shift, TimeSlot slot) =>
        shift is null ? ScheduleRefusals.OutsideShift
        : time.Absences.Any(slot.Overlaps) ? ScheduleRefusals.Absent
        : time.Bookings.Any(row => slot.Overlaps(row.Time)) ? ScheduleRefusals.Overlap
        : null;

    private async Task<string?> RefusalOfAsync(
        WorkOrder work, Guid membershipId, TimeSlot slot, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        if (!await assignments.TechniciansFor(work).AnyAsync(member => member.Id == membershipId, cancellationToken))
        {
            return ScheduleRefusals.NoPermission;
        }

        var rules = await persons.ReadAsync(
            work.FacilityId, [membershipId], [work.LocationId], zone, cancellationToken);
        return rules.RefusalOf(work, membershipId, slot);
    }

    internal static bool DoesWorkType(WorkforceProfile? profile, Guid workTypeId) =>
        profile is null || profile.WorkTypeIds.Count == 0 || profile.WorkTypeIds.Contains(workTypeId);

    internal static bool HasSkills(WorkforceProfile? profile, IEnumerable<Skill> needed) =>
        needed.All(skill => profile?.SkillIds.Contains(skill.Id) == true);
}
