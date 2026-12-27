using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Whole days in the time zone of each site. The same day begins and ends at another moment elsewhere.</summary>
/// <param name="From">The first day, or null for no beginning.</param>
/// <param name="To">The last day, which still belongs to the period, or null for no end.</param>
public sealed record WorkPeriod(DateOnly? From, DateOnly? To)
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
    public static WorkPeriod? Read(bool? today, DateOnly? from, DateOnly? to)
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

        RejectedException.ThrowIfAny(errors);
        return today == true ? Today : from is null && to is null ? null : new WorkPeriod(from, to);
    }

    /// <returns>The first moment of the period in a time zone and the first one after it, in UTC.</returns>
    public (DateTimeOffset Start, DateTimeOffset End) In(string timeZone, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var last = LastDays is null ? To ?? Latest : TodayIn(zone, now);
        return (WorkingTime.ToUtc(FirstDayIn(timeZone, now), 0, zone), WorkingTime.ToUtc(last.AddDays(1), 0, zone));
    }

    /// <returns>The date with which the period begins in a time zone.</returns>
    internal DateOnly FirstDayIn(string timeZone, DateTimeOffset now) => LastDays is { } days
        ? TodayIn(TimeZoneInfo.FindSystemTimeZoneById(timeZone), now).AddDays(1 - days)
        : From ?? Earliest;

    private static DateOnly TodayIn(TimeZoneInfo zone, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
}
