using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Reports;

/// <summary>How a card shows its report.</summary>
public enum CardShape
{
    Number,
    Table,
    Ring,
    Column,
    Line,
}

/// <summary>Which part of a figure a card shows.</summary>
public enum CardMeasure
{
    Value,
    Numerator,
    Denominator,

    /// <summary>How many records are behind the value.</summary>
    Rows,
}

public enum CardSize
{
    Small,
    Medium,
    Wide,
    Full,
}

/// <summary>A role of the theme, not a color, so that a card can be read in light and dark.</summary>
public enum CardColor
{
    Neutral,
    Accent,
    Good,
    Warning,
    Critical,
}

/// <summary>
/// One card of a dashboard. It holds the question and no answer, so it shows nothing that its reader may not see on the day
/// they open it (ADR-0073).
/// </summary>
/// <param name="Id">Chosen by the client, and unique inside the dashboard.</param>
/// <param name="Title">Null for the name of the report.</param>
/// <param name="ReportId">The source.</param>
/// <param name="Dimension">What the values are added up by. A number has none.</param>
/// <param name="RefreshMinutes">How often an open card asks again, or null for never.</param>
/// <param name="Target">The value to reach, in the unit of the report.</param>
/// <param name="IsTargetLimit">The value should stay at the target or below it.</param>
/// <param name="Filter">What the card asks for, unless the reader chooses something else.</param>
/// <param name="Days">The last days up to today, or the next ones for a report that looks ahead. Not with fixed days.</param>
/// <param name="ComparesBefore">Also shows the same number of days before.</param>
public sealed record DashboardCard(
    Guid Id, string? Title, string ReportId, CardShape Shape, CardMeasure Measure, ReportDimension? Dimension, CardSize Size,
    CardColor Color, int? RefreshMinutes, decimal? Target, bool IsTargetLimit, ReportFilter Filter, int? Days,
    bool ComparesBefore);

/// <summary>Cards in the order in which their owner put them.</summary>
public sealed class ReportBoard : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The only person who changes it.</summary>
    public required Guid UserId { get; init; }

    public required string Name { get; set; }

    /// <summary>Whoever has this right finds the dashboard too. Null for a private one.</summary>
    public Permission? SharedWith { get; set; }

    public required List<DashboardCard> Cards { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
