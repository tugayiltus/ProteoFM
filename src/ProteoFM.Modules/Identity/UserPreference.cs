using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>How a person reads a date.</summary>
public enum DateFormat
{
    /// <summary>As people write it in the language of the app.</summary>
    Language,
    DayMonthYear,
    MonthDayYear,
    YearMonthDay,
}

/// <summary>With which day a week begins on the screen of a person.</summary>
public enum WeekStart
{
    /// <summary>As people count it in the language of the app.</summary>
    Language,
    Monday,
    Saturday,
    Sunday,
}

/// <summary>How a person wants to see dates in one organization. No date and no due time changes by it.</summary>
public sealed record UserPreferences(
    [property: JsonRequired] DateFormat DateFormat, [property: JsonRequired] WeekStart WeekStart)
{
    public static UserPreferences Default { get; } = new(DateFormat.Language, WeekStart.Language);
}

/// <summary>The stored choice of one person. There is no row before the first change.</summary>
public sealed class UserPreference : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required DateFormat DateFormat { get; init; }

    public required WeekStart WeekStart { get; init; }
}
