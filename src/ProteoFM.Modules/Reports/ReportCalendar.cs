using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// The days of a planned report. It counts in days of the site and turns them into a moment last, so a change of the clock
/// neither skips a run nor makes a second one.
/// </summary>
public static class ReportCalendar
{
    public const int DaysOfWeek = 7;

    /// <summary>Every month has it.</summary>
    public const int LastDayOfMonth = 28;

    public const int MinutesOfDay = 1440;

    /// <summary>The first day after another one on which the report runs.</summary>
    /// <param name="day">The day of the week or of the month. A daily report has none.</param>
    public static DateOnly NextDay(DateOnly after, ReportFrequency frequency, int? day)
    {
        var next = after.AddDays(1);
        while (!RunsOn(next, frequency, day))
        {
            next = next.AddDays(1);
        }

        return next;
    }

    /// <summary>
    /// What a run is about: the day, the week or the month before it, or for a report that looks ahead as many days from the
    /// day of the run.
    /// </summary>
    public static (DateOnly From, DateOnly To) PeriodOf(DateOnly runDay, ReportFrequency frequency, bool looksAhead)
    {
        var monthStart = new DateOnly(runDay.Year, runDay.Month, 1);
        return (frequency, looksAhead) switch
        {
            (ReportFrequency.Daily, false) => (runDay.AddDays(-1), runDay.AddDays(-1)),
            (ReportFrequency.Daily, true) => (runDay, runDay),
            (ReportFrequency.Weekly, false) => (runDay.AddDays(-DaysOfWeek), runDay.AddDays(-1)),
            (ReportFrequency.Weekly, true) => (runDay, runDay.AddDays(DaysOfWeek - 1)),
            (_, false) => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            (_, true) => (runDay, runDay.AddMonths(1).AddDays(-1)),
        };
    }

    /// <summary>A time that is skipped in spring runs at the end of the gap. One that comes twice in autumn runs at the first.</summary>
    public static DateTimeOffset MomentOf(DateOnly day, int minute, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return WorkingTime.ToUtc(day, minute, zone);
    }

    private static bool RunsOn(DateOnly date, ReportFrequency frequency, int? day) => frequency switch
    {
        ReportFrequency.Daily => true,
        ReportFrequency.Weekly => date.DayOfWeek == (DayOfWeek)(day!.Value % DaysOfWeek),
        _ => date.Day == day,
    };
}
