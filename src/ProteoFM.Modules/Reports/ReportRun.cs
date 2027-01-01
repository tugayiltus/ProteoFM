using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Reports;

public enum ReportRunState
{
    /// <summary>The message is on its way.</summary>
    Waiting,
    Sent,

    /// <summary>The recipient may not open the report any more, so nothing was sent.</summary>
    Refused,
    Failed,
    Cancelled,
}

/// <summary>
/// One delivery of a planned report: one recipient and one period. It keeps the question and no file. The file is written when
/// the recipient asks for it, with the rights of that moment.
/// </summary>
public sealed class ReportRun : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ScheduleId { get; init; }

    /// <summary>The person who planned it, and who can repeat or cancel it.</summary>
    public required Guid OwnerId { get; init; }

    /// <summary>The only person who can open the file.</summary>
    public required Guid RecipientId { get; init; }

    /// <summary>The name of the schedule at that time.</summary>
    public required string Name { get; init; }

    public required string ReportId { get; init; }

    public required ReportFilter Filter { get; init; }

    public required ReportFormat Format { get; init; }

    /// <summary>The language of the schedule at that time, or null for the one of the recipient.</summary>
    public string? Language { get; init; }

    public required DateOnly PeriodFrom { get; init; }

    public required DateOnly PeriodTo { get; init; }

    public ReportRunState State { get; set; }

    public int Attempts { get; set; }

    /// <summary>The kind of the last failure. Never its message, which can hold an address.</summary>
    public string? LastError { get; set; }

    /// <summary>When a failed delivery is tried again without anybody.</summary>
    public DateTimeOffset? NextTryAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? SentAt { get; set; }

    /// <summary>The end of the link.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>The first time that the recipient opened the file.</summary>
    public DateTimeOffset? DownloadedAt { get; set; }

    public int Version { get; set; } = 1;
}
