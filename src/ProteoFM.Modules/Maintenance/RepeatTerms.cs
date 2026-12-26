using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>When something repeats, as a person entered it. The rules are the same for a plan and for a round.</summary>
internal sealed record RepeatTerms(
    RecurrenceUnit Unit, int Every, DateOnly StartsOn, DateOnly? EndsOn, int LocalMinute, string? TimeZone,
    IReadOnlyList<int>? Months, IReadOnlyList<DateOnly>? SkippedDays)
{
    private const int MostSkippedDays = 100;
    private const int StartYears = 10;
    private const int LastMonth = 12;

    /// <summary>Adds what is wrong, by the name of the field.</summary>
    public void Check(Dictionary<string, string[]> errors, DateTimeOffset now)
    {
        if (Every is < 1 or > Recurrence.LongestDistance)
        {
            errors["every"] = ["recurrence.every_range"];
        }

        if (LocalMinute is < 0 or > Recurrence.LastMinute)
        {
            errors["localMinute"] = ["recurrence.local_minute"];
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (StartsOn < today.AddYears(-StartYears) || StartsOn > today.AddYears(StartYears))
        {
            errors["startsOn"] = ["maintenance.starts_range"];
        }

        if (EndsOn < StartsOn)
        {
            errors["endsOn"] = ["recurrence.ends_too_early"];
        }

        if (TimeZone is null || !TimeZoneNames.IsSupported(TimeZone))
        {
            errors["timeZone"] = ["not_supported"];
        }

        if (Months is null || Months.Any(month => month is < 1 or > LastMonth))
        {
            errors["months"] = ["maintenance.months_range"];
        }

        if (SkippedDays is null || SkippedDays.Count > MostSkippedDays)
        {
            errors["skippedDays"] = ["maintenance.skipped_days_range"];
        }
    }
}
