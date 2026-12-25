using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Sla;

/// <summary>Hours of one weekday, in minutes since local midnight. A day can have several.</summary>
/// <param name="Day">The weekday.</param>
/// <param name="FromMinute">0 to 1439.</param>
/// <param name="ToMinute">Later than the beginning, at most 1440, which is the end of the day.</param>
public sealed record WorkingHours(DayOfWeek Day, int FromMinute, int ToMinute);

/// <summary>What the computation of working time needs to know about a calendar.</summary>
public sealed record CalendarVersion(
    string TimeZone, IReadOnlyCollection<WorkingHours> Hours, IReadOnlyCollection<DateOnly> Holidays);

/// <summary>
/// One version of the hours in which an organization works. A published version never changes, so that a
/// target that was computed with it can always be computed again.
/// </summary>
public sealed class WorkCalendar : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Shared by all versions of one calendar. It is the id of the first version.</summary>
    public required Guid SeriesId { get; init; }

    /// <summary>Counts the versions of one calendar from 1.</summary>
    public required int Number { get; init; }

    public required string Name { get; set; }

    /// <summary>An IANA name.</summary>
    public required string TimeZone { get; set; }

    public required List<WorkingHours> Hours { get; set; }

    /// <summary>Local days without working time.</summary>
    public required List<DateOnly> Holidays { get; set; }

    /// <summary>Empty while this is a draft.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    /// <summary>What the computation of working time needs of this version.</summary>
    public CalendarVersion Rules => new(TimeZone, Hours, Holidays);
}
