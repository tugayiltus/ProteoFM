namespace ProteoFM.Modules.Sla;

/// <summary>Counts only the time in which an organization works.</summary>
public static class WorkingTime
{
    /// <summary>
    /// No target lies further ahead. Without this limit, a calendar with one minute per week and a long target would
    /// walk through thousands of years for every new piece of work.
    /// </summary>
    public static readonly TimeSpan Horizon = TimeSpan.FromDays(3653);

    /// <returns>The moment at which this much working time has passed, at the latest at the horizon.</returns>
    public static DateTimeOffset Add(DateTimeOffset from, TimeSpan working, CalendarVersion calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentOutOfRangeException.ThrowIfLessThan(working, TimeSpan.Zero);
        if (working == TimeSpan.Zero)
        {
            return from;
        }

        var left = working;
        var last = from.ToUniversalTime() + Horizon;
        foreach (var (start, end) in Periods(from, calendar))
        {
            if (start >= last)
            {
                return last;
            }

            if (left <= end - start)
            {
                return start + left;
            }

            left -= end - start;
        }

        throw new InvalidOperationException("The calendar has no working time.");
    }

    /// <returns>The working time between two moments, or zero when the second one is not later.</returns>
    public static TimeSpan Between(DateTimeOffset from, DateTimeOffset to, CalendarVersion calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var sum = TimeSpan.Zero;
        foreach (var (start, end) in Periods(from, calendar).TakeWhile(period => period.Start < to))
        {
            sum += (end < to ? end : to) - start;
        }

        return sum;
    }

    /// <summary>The working periods after a moment, in order, in UTC. Ends only when no weekday has hours.</summary>
    private static IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> Periods(
        DateTimeOffset from, CalendarVersion calendar)
    {
        if (calendar.Hours.Count == 0)
        {
            yield break;
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(calendar.TimeZone);
        var holidays = calendar.Holidays.ToHashSet();
        var hours = calendar.Hours.OrderBy(row => row.FromMinute).ToLookup(row => row.Day);
        for (var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(from, zone).DateTime); ; day = day.AddDays(1))
        {
            if (holidays.Contains(day))
            {
                continue;
            }

            foreach (var row in hours[day.DayOfWeek])
            {
                var start = ToUtc(day, row.FromMinute, zone);
                var end = ToUtc(day, row.ToMinute, zone);
                start = start < from ? from.ToUniversalTime() : start;
                if (start < end)
                {
                    yield return (start, end);
                }
            }
        }
    }

    /// <summary>
    /// A local time that is skipped in spring becomes the end of the gap. One that comes twice in autumn is the
    /// first of the two, for the beginning and for the end of a period, so that periods never overlap.
    /// </summary>
    internal static DateTimeOffset ToUtc(DateOnly day, int minute, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue).AddMinutes(minute);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
