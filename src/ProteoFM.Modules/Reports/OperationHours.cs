using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Reports;

/// <summary>The hours of the day at a site. Two sites in different zones have different hours at the same moment.</summary>
public static class OperationHours
{
    /// <summary>The hour of the day, from 0 to 23. When the clock goes back, two hours have the same number.</summary>
    public static int Of(DateTimeOffset time, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(time, zone).Hour;

    /// <summary>Whether a shift was on. One that passes midnight began on the day before.</summary>
    public static bool IsIn(Shift shift, DateTimeOffset time, TimeZoneInfo zone)
    {
        var day = zone.DayOf(time);
        return ShiftTimes.Between(shift, day.AddDays(-1), day, zone)
            .Any(row => row.Time.StartsAt <= time && time < row.Time.EndsAt);
    }

    /// <summary>
    /// Cuts a time into the hours of the day. The hour that comes twice keeps both of its lengths, and the one that the clock
    /// leaves out gets nothing.
    /// </summary>
    public static IEnumerable<(int Hour, TimeSpan Length)> Split(DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone)
    {
        while (start < end)
        {
            var local = TimeZoneInfo.ConvertTime(start, zone);
            var next = start + (TimeSpan.FromHours(1) - (local.TimeOfDay - TimeSpan.FromHours(local.Hour)));
            var stop = next < end ? next : end;
            yield return (local.Hour, stop - start);
            start = stop;
        }
    }
}
