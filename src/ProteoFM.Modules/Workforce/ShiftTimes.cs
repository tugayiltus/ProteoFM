using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Workforce;

/// <summary>A period between two points in time. The end does not belong to it.</summary>
public sealed record TimeSlot(DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    public int Minutes => (int)(EndsAt - StartsAt).TotalMinutes;

    public bool Overlaps(TimeSlot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return StartsAt < other.EndsAt && other.StartsAt < EndsAt;
    }

    /// <summary>The minutes that both have in common.</summary>
    public int MinutesIn(TimeSlot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var start = StartsAt > other.StartsAt ? StartsAt : other.StartsAt;
        var end = EndsAt < other.EndsAt ? EndsAt : other.EndsAt;
        return start < end ? (int)(end - start).TotalMinutes : 0;
    }

    /// <summary>The time that both have in common. Only for periods that overlap.</summary>
    public TimeSlot Common(TimeSlot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new TimeSlot(
            StartsAt > other.StartsAt ? StartsAt : other.StartsAt, EndsAt < other.EndsAt ? EndsAt : other.EndsAt);
    }

    public bool Contains(TimeSlot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return StartsAt <= other.StartsAt && other.EndsAt <= EndsAt;
    }
}

/// <summary>A shift on one date. The date is the day on which it starts.</summary>
public sealed record ShiftOccurrence(Shift Shift, DateOnly On, TimeSlot Time);

/// <summary>Turns shifts into points in time, and finds the free time in them.</summary>
public static class ShiftTimes
{
    private const int DaysOfWeek = 7;

    /// <summary>The occurrences that start on one of these days. The clock changes are part of their length.</summary>
    public static IEnumerable<ShiftOccurrence> Between(Shift shift, DateOnly from, DateOnly to, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(zone);
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (!shift.Weekdays.Contains(NumberOf(day.DayOfWeek)))
            {
                continue;
            }

            var end = shift.EndMinute > shift.StartMinute ? day : day.AddDays(1);
            var time = new TimeSlot(
                WorkingTime.ToUtc(day, shift.StartMinute, zone), WorkingTime.ToUtc(end, shift.EndMinute, zone));

            // The hour that the clock leaves out can be a whole shift.
            if (time.Minutes > 0)
            {
                yield return new ShiftOccurrence(shift, day, time);
            }
        }
    }

    /// <summary>What is left of a period without the others. They may overlap each other and stand in any order.</summary>
    public static IReadOnlyList<TimeSlot> Free(TimeSlot period, IEnumerable<TimeSlot> taken)
    {
        ArgumentNullException.ThrowIfNull(period);
        var free = new List<TimeSlot>();
        var start = period.StartsAt;
        foreach (var slot in taken.Where(period.Overlaps).OrderBy(slot => slot.StartsAt))
        {
            if (slot.StartsAt > start)
            {
                free.Add(new TimeSlot(start, slot.StartsAt));
            }

            start = slot.EndsAt > start ? slot.EndsAt : start;
        }

        if (start < period.EndsAt)
        {
            free.Add(new TimeSlot(start, period.EndsAt));
        }

        return free;
    }

    /// <summary>The first start at which this much time is free in one piece. Null when there is none.</summary>
    public static DateTimeOffset? FirstStart(IEnumerable<TimeSlot> free, int minutes, DateTimeOffset notBefore) => free
        .Select(slot => slot with { StartsAt = slot.StartsAt > notBefore ? slot.StartsAt : notBefore })
        .Where(slot => slot.EndsAt - slot.StartsAt >= TimeSpan.FromMinutes(minutes))
        .Select(slot => (DateTimeOffset?)slot.StartsAt).Min();

    private static int NumberOf(DayOfWeek day) => day is DayOfWeek.Sunday ? DaysOfWeek : (int)day;
}
