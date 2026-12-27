using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Controls;

/// <summary>Days of controls and certificates are days at the site of the asset, not days of the server.</summary>
internal static class SiteDays
{
    /// <summary>The minute of the local day at which a reminder goes out: 06:00.</summary>
    private const int NoticeMinute = 6 * 60;

    public static DateOnly DayOf(this TimeZoneInfo zone, DateTimeOffset time) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);

    public static DateTimeOffset NoticeOn(this TimeZoneInfo zone, DateOnly day) =>
        WorkingTime.ToUtc(day, NoticeMinute, zone);
}
