using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Reports;

/// <summary>What a row of a report opens.</summary>
public enum ReportSubject
{
    WorkOrder,
    Person,
    MaintenancePlan,
    Asset,
    Meter,
    Inspection,
    InspectionRound,
    Finding,
    ControlPlan,
    Certificate,
    Vendor,
    Part,
    PurchaseOrder,
    Budget,
}

/// <summary>What the values of a report are.</summary>
public enum ReportUnit
{
    Count,
    Percent,
    Minutes,
    Hours,
    Days,
    Points,

    /// <summary>An amount in the unit of the part or the meter. Different units are never added.</summary>
    Quantity,

    /// <summary>An amount in the currency of the row. Different currencies are never added.</summary>
    Money,
}

/// <summary>How many rows become one value.</summary>
public enum ReportFold
{
    Sum,

    /// <summary>All numerators against all denominators, in percent.</summary>
    Share,

    /// <summary>All numerators against all denominators.</summary>
    Mean,
    Lowest,
    Highest,
}

/// <summary>
/// The one shape of everything that a report counts. Totals, groups, rows and files are all made of the same facts, so they
/// cannot differ (ADR-0073).
/// </summary>
/// <param name="Id">The record that the row opens.</param>
/// <param name="Name">What people know the record by.</param>
/// <param name="On">The day at the site that the report counts it on, or null when the report shows how things are now.</param>
/// <param name="Numerator">The value, or null when it is not known or the reader may not know it.</param>
internal sealed record ReportFact(Guid Id, string Name, Guid FacilityId, DateOnly? On, decimal? Numerator)
{
    /// <summary>What the value is held against. Zero means that there is nothing to judge.</summary>
    public decimal Denominator { get; init; } = 1;

    public Guid? AssetId { get; init; }

    public Guid? TeamId { get; init; }

    /// <summary>Splits the report further, for example the state or the reason.</summary>
    public ReportKind? Kind { get; init; }

    /// <summary>The currency, or the unit of the part or the meter.</summary>
    public string? Unit { get; init; }

    /// <summary>Set when the unit is that of a part, which has a name in each language.</summary>
    public Parts.PartUnit? PartUnit { get; init; }

    /// <summary>Labour is left out, because this person may not see it (ADR-0068).</summary>
    public bool IsPartial { get; init; }
}

/// <param name="Key">Stays the same in every language.</param>
/// <param name="Name">What somebody wrote, or null when the key has a name in each language.</param>
internal sealed record ReportKind(string Key, string? Name = null)
{
    public static ReportKind Of<T>(T value)
        where T : struct, Enum => new($"{typeof(T).Name}.{value}");
}

/// <summary>Who asks, and for which sites and days.</summary>
/// <param name="Zones">The sites that count, with their time zones. A site outside of them is in no report.</param>
/// <param name="From">The first day. It means nothing for a report that shows how things are now.</param>
/// <param name="To">The last day.</param>
internal sealed record ReportQuestion(
    ActiveSession Active, IReadOnlyCollection<AccessGrant> Grants, IReadOnlyDictionary<Guid, TimeZoneInfo> Zones,
    DateOnly From, DateOnly To, DateTimeOffset Now)
{
    /// <summary>No time zone is further away from UTC.</summary>
    private const int DaysAround = 1;

    public Guid? TeamId { get; init; }

    public Guid? AssetId { get; init; }

    public Guid UserId => Active.UserId;

    /// <summary>In a form that a query can carry.</summary>
    public Guid[] Sites { get; } = [.. Zones.Keys];

    public AccessScope Scope => new(Sites);

    /// <summary>Not after the first moment of the first day at any site. The exact day is checked by <see cref="Holds"/>.</summary>
    public DateTimeOffset Earliest => At(From.AddDays(-DaysAround));

    /// <summary>Not before the last moment of the last day at any site.</summary>
    public DateTimeOffset Latest => At(To.AddDays(DaysAround + 1));

    public DateOnly DayAt(Guid facilityId, DateTimeOffset time) => Zones[facilityId].DayOf(time);

    public DateOnly TodayAt(Guid facilityId) => DayAt(facilityId, Now);

    /// <summary>Not before today at any site.</summary>
    public DateOnly DayOfLatestSite() => Zones.Count == 0 ? DateOnly.MinValue : Zones.Values.Max(zone => zone.DayOf(Now));

    /// <summary>The first moment of the first day at a site.</summary>
    public DateTimeOffset StartAt(Guid facilityId) => WorkingTime.ToUtc(From, 0, Zones[facilityId]);

    /// <summary>The moment after the last day at a site.</summary>
    public DateTimeOffset EndAt(Guid facilityId) => WorkingTime.ToUtc(To.AddDays(1), 0, Zones[facilityId]);

    public bool Holds(DateOnly day) => day >= From && day <= To;

    public bool Holds(Guid facilityId, DateTimeOffset time) => Holds(DayAt(facilityId, time));

    private static DateTimeOffset At(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}

internal static class ReportLimits
{
    /// <summary>What one report holds at most, on the screen and in a file.</summary>
    public const int MostRows = ReportExportService.LargestExport;

    public static RejectedException TooLarge() => new(RejectionKind.Mismatch, "report.export_too_large");

    /// <summary>For a source that groups what it read. It must not group half of the rows.</summary>
    public static List<T> Whole<T>(this List<T> rows) => rows.Count > MostRows ? throw TooLarge() : rows;
}
