using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Reports;

public enum ReportFrequency
{
    Daily,
    Weekly,
    Monthly,
}

public enum ReportScheduleState
{
    Active,

    /// <summary>The owner stopped it.</summary>
    Stopped,

    /// <summary>Its last day is over.</summary>
    Ended,

    /// <summary>The owner may not open the report any more, so nobody answers for it.</summary>
    OwnerWithoutRight,
}

/// <summary>
/// A report that people get regularly. Every recipient gets an own link, and an answer of their own rights (ADR-0073).
/// </summary>
public sealed class ReportSchedule : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The only person who sees and changes it.</summary>
    public required Guid UserId { get; init; }

    /// <summary>The site whose clock and calendar count. The filter says which sites the report is about.</summary>
    public required Guid FacilityId { get; set; }

    public required string Name { get; set; }

    public required string ReportId { get; set; }

    /// <summary>Without days: each run has its own period.</summary>
    public required ReportFilter Filter { get; set; }

    public required ReportFormat Format { get; set; }

    /// <summary>The language of the message and the file, or null for the one of each recipient.</summary>
    public string? Language { get; set; }

    public required ReportFrequency Frequency { get; set; }

    /// <summary>From 1 for Monday to 7 for a weekly one, the day of the month for a monthly one, or null for a daily one.</summary>
    public int? Day { get; set; }

    /// <summary>The minute of the day at the site.</summary>
    public required int Minute { get; set; }

    /// <summary>The memberships of the recipients.</summary>
    public required List<Guid> RecipientIds { get; set; }

    /// <summary>The last day on which it runs.</summary>
    public required DateOnly ValidUntil { get; set; }

    public ReportScheduleState State { get; set; }

    /// <summary>Null when it does not run any more.</summary>
    public DateTimeOffset? NextRunAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
