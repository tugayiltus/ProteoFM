using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Security;

/// <summary>From the least to the most serious.</summary>
public enum IncidentSeverity
{
    Low,
    Medium,
    High,
    Critical,
}

public enum IncidentState
{
    Open,

    /// <summary>The guards are done with it, and a supervisor has not looked at it yet.</summary>
    Resolved,

    /// <summary>A supervisor has looked at it. Nothing changes any more.</summary>
    Closed,
}

/// <summary>
/// Something that happened to the safety of a place. It is a record of its own and no work order, so that nothing that shows
/// work orders can show it. Only <see cref="Identity.Permission.HandleIncidents"/> opens it (ADR-0066).
/// </summary>
public sealed class SecurityIncident : ITenantOwned
{
    /// <summary>The kind of subject in the audit log. An event about an incident carries identifiers and no words.</summary>
    internal const string Subject = "security_incident";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public Guid? LocationId { get; init; }

    public required IncidentSeverity Severity { get; init; }

    public required IncidentState State { get; set; }

    public required string Title { get; init; }

    public required string Description { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required Guid ReportedBy { get; init; }

    public required DateTimeOffset ReportedAt { get; init; }

    /// <summary>Who answers for it now. At first the person who recorded it, and after a handover the one who accepted it.</summary>
    public required Guid HolderId { get; set; }

    public DateTimeOffset? FirstResponseAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>When the next level is told. Empty once somebody has answered, or when nobody is left to tell.</summary>
    public DateTimeOffset? NextNoticeAt { get; set; }

    public required int Version { get; set; }
}

public enum IncidentEntryKind
{
    /// <summary>What somebody did about it.</summary>
    Response,

    /// <summary>What ended it.</summary>
    Resolution,

    /// <summary>The supervisor found it not finished.</summary>
    SentBack,

    /// <summary>The supervisor closed it.</summary>
    Reviewed,

    /// <summary>It went to the next shift. The author is the person who accepted it.</summary>
    HandedOver,
}

/// <summary>One step in the history of an incident. Nobody changes it later.</summary>
public sealed class SecurityIncidentEntry : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid IncidentId { get; init; }

    public required IncidentEntryKind Kind { get; init; }

    /// <summary>Empty only for a review without a remark and for a handover.</summary>
    public string? Text { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>A piece of evidence. It stays when its file was harmful and is gone, so that nobody misses it.</summary>
public sealed class SecurityIncidentFile : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid IncidentId { get; init; }

    public Guid? FileId { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>Who is told when nobody answers.</summary>
public enum IncidentNoticeLevel
{
    /// <summary>The other guards of the facility, at once.</summary>
    Guards = 1,

    /// <summary>The guards who also plan the work of the facility.</summary>
    Supervisors = 2,

    /// <summary>The administrators of the organization.</summary>
    Administrators = 3,
}

/// <summary>One link in the chain of notices. The key has the level, so a level is told once.</summary>
public sealed class SecurityIncidentNotice : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid IncidentId { get; init; }

    public required IncidentNoticeLevel Level { get; init; }

    /// <summary>How many people were told.</summary>
    public required int Recipients { get; init; }

    public required DateTimeOffset SentAt { get; init; }
}
