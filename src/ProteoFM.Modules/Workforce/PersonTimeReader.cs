using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Workforce;

/// <summary>One shift of a person on one date, with what is planned in it.</summary>
/// <param name="On">The day on which the shift starts.</param>
/// <param name="Minutes">The length without the absences of the person.</param>
/// <param name="BookedMinutes">Bookings in the shift, also those of other sites.</param>
/// <param name="LeftMinutes">What is still free from now on.</param>
public sealed record ShiftLoad(
    Guid ShiftId, string ShiftName, DateOnly On, DateTimeOffset StartsAt, DateTimeOffset EndsAt, int Minutes,
    int BookedMinutes, int LeftMinutes);

/// <summary>A booking that counts, as a period of the person.</summary>
internal sealed record BookedSlot(Guid? BookingId, TimeSlot Time);

/// <summary>When one person works in a site, and what stands in the way.</summary>
internal sealed record PersonTime(
    IReadOnlyList<ShiftOccurrence> Shifts, IReadOnlyList<TimeSlot> Absences, IReadOnlyList<BookedSlot> Bookings)
{
    public PersonTime Without(Guid? bookingId) =>
        this with { Bookings = [.. Bookings.Where(row => bookingId is null || row.BookingId != bookingId)] };

    public PersonTime With(TimeSlot slot) => this with { Bookings = [.. Bookings, new BookedSlot(null, slot)] };

    public IReadOnlyList<TimeSlot> FreeIn(ShiftOccurrence shift) => FreeIn(shift, []);

    /// <param name="closed">Times in which the person must not do the work, although nothing is planned.</param>
    public IReadOnlyList<TimeSlot> FreeIn(ShiftOccurrence shift, IReadOnlyList<TimeSlot> closed) =>
        ShiftTimes.Free(shift.Time, [.. Absences, .. Bookings.Select(row => row.Time), .. closed]);

    public ShiftLoad LoadOf(ShiftOccurrence shift, DateTimeOffset now)
    {
        var rest = new TimeSlot(now, DateTimeOffset.MaxValue);
        return new ShiftLoad(
            shift.Shift.Id, shift.Shift.Name, shift.On, shift.Time.StartsAt, shift.Time.EndsAt,
            ShiftTimes.Free(shift.Time, Absences).Sum(slot => slot.Minutes),
            Bookings.Sum(row => row.Time.MinutesIn(shift.Time)),
            FreeIn(shift).Sum(slot => slot.MinutesIn(rest)));
    }
}

/// <summary>Reads the shifts, absences and bookings of people.</summary>
public sealed class PersonTimeReader(ProteoDbContext context)
{
    internal async Task<TimeZoneInfo> ZoneOfAsync(Guid facilityId, CancellationToken cancellationToken) =>
        TimeZoneInfo.FindSystemTimeZoneById(await context.Facilities.Where(row => row.Id == facilityId)
            .Select(row => row.TimeZone).SingleAsync(cancellationToken));

    /// <summary>
    /// Reads the shifts of the site that start on one of these days. Bookings and absences belong to the person, so they
    /// count from every site.
    /// </summary>
    internal async Task<Dictionary<Guid, PersonTime>> ReadAsync(
        Guid facilityId, IReadOnlyCollection<Guid> people, DateOnly from, DateOnly to, TimeZoneInfo zone,
        CancellationToken cancellationToken)
    {
        var begin = WorkingTime.ToUtc(from, 0, zone);
        // A night shift of the last day goes on in the next one.
        var end = WorkingTime.ToUtc(to.AddDays(2), 0, zone);
        var shifts = await context.Shifts.AsNoTracking().Where(row => row.FacilityId == facilityId && row.IsActive)
            .ToListAsync(cancellationToken);
        var shiftIds = shifts.ConvertAll(row => row.Id);
        var members = (await context.ShiftMembers.AsNoTracking()
            .Where(row => people.Contains(row.MembershipId) && shiftIds.Contains(row.ShiftId))
            .ToListAsync(cancellationToken)).ToLookup(row => row.MembershipId, row => row.ShiftId);
        var absences = (await context.Absences.AsNoTracking()
            .Where(row => people.Contains(row.MembershipId) && row.EndsAt > begin && row.StartsAt < end)
            .ToListAsync(cancellationToken)).ToLookup(row => row.MembershipId);
        var outside = (await context.OutsideAvailabilities.AsNoTracking().Where(OutsidePlan.IsAway)
            .Where(row => people.Contains(row.MembershipId) && row.EndsAt > begin && row.StartsAt < end)
            .ToListAsync(cancellationToken)).ToLookup(row => row.MembershipId);
        var bookings = (await context.Bookings.AsNoTracking()
            .Where(row => people.Contains(row.MembershipId) && row.ReleasedAt == null
                && row.EndsAt > begin && row.StartsAt < end)
            .ToListAsync(cancellationToken)).ToLookup(row => row.MembershipId);
        var occurrences = shifts.ToDictionary(
            row => row.Id, row => ShiftTimes.Between(row, from, to, zone).ToList());
        return people.Distinct().ToDictionary(id => id, id => new PersonTime(
            [.. members[id].SelectMany(shift => occurrences[shift])
                .OrderBy(row => row.Time.StartsAt).ThenBy(row => row.Shift.Id)],
            [
                .. absences[id].Select(row => new TimeSlot(row.StartsAt, row.EndsAt)),
                .. outside[id].Select(row => new TimeSlot(row.StartsAt, row.EndsAt)),
            ],
            [.. bookings[id].Select(row => new BookedSlot(row.Id, new TimeSlot(row.StartsAt, row.EndsAt)))]));
    }
}
