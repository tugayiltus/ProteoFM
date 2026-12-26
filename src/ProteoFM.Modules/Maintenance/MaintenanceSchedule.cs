using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>
/// The periods of a plan. The preview, the calendar, the conflict check and the worker all read them here, so they show
/// the same days.
/// </summary>
/// <param name="Unit">Days, weeks or months.</param>
/// <param name="Every">1 to 365 units.</param>
/// <param name="StartsOn">The first period. All others count from it.</param>
/// <param name="LocalMinute">The minute of the day in the time zone.</param>
/// <param name="Zone">The time zone of the plan.</param>
/// <param name="EndsOn">The last day that can be a period.</param>
/// <param name="Months">The months of the season, 1 to 12. Empty means the whole year.</param>
/// <param name="SkippedDays">Days that are left out.</param>
public sealed record MaintenanceSchedule(
    RecurrenceUnit Unit, int Every, DateOnly StartsOn, int LocalMinute, TimeZoneInfo Zone, DateOnly? EndsOn,
    IReadOnlyCollection<int> Months, IReadOnlyCollection<DateOnly> SkippedDays)
{
    private const int LongestMonth = 31;

    /// <summary>A season that never meets a period would be searched for ever without it.</summary>
    private static readonly DateOnly Horizon = new(2200, 1, 1);

    /// <summary>The periods after a day, in order.</summary>
    /// <param name="last">The last day that was dealt with, or null for the first period.</param>
    public IEnumerable<Occurrence> After(DateOnly? last)
    {
        var end = EndsOn < Horizon ? EndsOn.Value : Horizon;
        for (var step = last is { } from ? StepsBefore(from) : 0; ; step++)
        {
            var day = Unit.After(StartsOn, Every, step);
            if (day > end)
            {
                yield break;
            }

            if ((last is null || day > last) && (Months.Count == 0 || Months.Contains(day.Month))
                && !SkippedDays.Contains(day))
            {
                yield return new(day, At(day, LocalMinute));
            }
        }
    }

    /// <summary>The moment of a time of the day in the time zone of the plan.</summary>
    public DateTimeOffset At(DateOnly day, int minute) => WorkingTime.ToUtc(day, minute, Zone);

    /// <summary>The day in the time zone of the plan.</summary>
    public DateOnly DayOf(DateTimeOffset time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, Zone).DateTime);

    /// <summary>A number of steps that surely does not pass the day. A plan that runs for years is not counted from its start.</summary>
    private int StepsBefore(DateOnly day)
    {
        var days = day.DayNumber - StartsOn.DayNumber;
        var distance = Unit is RecurrenceUnit.Month ? Every * LongestMonth : Unit.ShortestDays(Every);
        return days <= 0 ? 0 : days / distance;
    }
}
