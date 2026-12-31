using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// Whole days in the time zone of each site, or a part of the first and the last one. The same day begins and ends at another
/// moment elsewhere.
/// </summary>
/// <param name="From">The first day, or null for no beginning.</param>
/// <param name="To">The last day, which still belongs to the period, or null for no end.</param>
/// <param name="FromTime">When the period begins on its first day, or null for the beginning of that day.</param>
/// <param name="ToTime">The first moment of the last day that does not belong to it, or null for the whole day.</param>
public sealed record WorkPeriod(DateOnly? From, DateOnly? To, TimeOnly? FromTime = null, TimeOnly? ToTime = null)
{
    /// <summary>Days outside of this range are a mistake, and are refused before anybody computes with them.</summary>
    private static readonly DateOnly Earliest = new(1900, 1, 1);

    private static readonly DateOnly Latest = new(2999, 12, 31);

    /// <summary>The present day of each site, which is not the same date everywhere.</summary>
    public static WorkPeriod Today { get; } = new(null, null) { LastDays = 1 };

    /// <summary>The present day of each site and the six before it.</summary>
    internal static WorkPeriod LastWeek { get; } = new(null, null) { LastDays = 7 };

    /// <summary>Everything, from the first day to the last.</summary>
    internal static WorkPeriod Always { get; } = new(null, null);

    public bool IsToday => LastDays == 1;

    /// <summary>How many days the period has that ends today at each site, or null when it names its days.</summary>
    private int? LastDays { get; init; }

    /// <returns>The period that the address names, or null when it names none.</returns>
    public static WorkPeriod? Read(
        bool? today, DateOnly? from, DateOnly? to, TimeOnly? fromTime = null, TimeOnly? toTime = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (from < Earliest || from > Latest || (from is not null && today == true))
        {
            errors["from"] = ["invalid"];
        }

        if (to < Earliest || to > Latest || to < from || (to is not null && today == true))
        {
            errors["to"] = ["invalid"];
        }

        // A time says nothing without its day, and no list shows more than minutes.
        if (fromTime is { } first && (from is null || !IsWholeMinute(first)))
        {
            errors["fromTime"] = ["invalid"];
        }

        if (toTime is { } last && (to is null || !IsWholeMinute(last) || (from == to && last <= (fromTime ?? TimeOnly.MinValue))))
        {
            errors["toTime"] = ["invalid"];
        }

        RejectedException.ThrowIfAny(errors);
        return today == true ? Today : from is null && to is null ? null : new WorkPeriod(from, to, fromTime, toTime);
    }

    /// <returns>The first moment of the period in a time zone and the first one after it, in UTC.</returns>
    public (DateTimeOffset Start, DateTimeOffset End) In(string timeZone, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var last = LastDays is null ? To ?? Latest : TodayIn(zone, now);
        return (
            WorkingTime.ToUtc(FirstDayIn(timeZone, now), MinuteOf(FromTime ?? TimeOnly.MinValue), zone),
            ToTime is { } end
                ? WorkingTime.ToUtc(last, MinuteOf(end), zone)
                : WorkingTime.ToUtc(last.AddDays(1), 0, zone));
    }

    /// <returns>The date with which the period begins in a time zone.</returns>
    internal DateOnly FirstDayIn(string timeZone, DateTimeOffset now) => LastDays is { } days
        ? TodayIn(TimeZoneInfo.FindSystemTimeZoneById(timeZone), now).AddDays(1 - days)
        : From ?? Earliest;

    private static bool IsWholeMinute(TimeOnly time) => time.Ticks % TimeSpan.TicksPerMinute == 0;

    private static int MinuteOf(TimeOnly time) => (int)(time.Ticks / TimeSpan.TicksPerMinute);

    private static DateOnly TodayIn(TimeZoneInfo zone, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
}
