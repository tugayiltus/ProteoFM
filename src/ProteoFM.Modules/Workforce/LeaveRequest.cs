using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

public enum LeaveStatus
{
    /// <summary>Nobody has decided. The plan does not know about it.</summary>
    Waiting,

    /// <summary>The person is absent in this time.</summary>
    Approved,

    Rejected,

    /// <summary>The person took it back, or a planner took the absence away.</summary>
    Cancelled,
}

/// <summary>
/// The wish of a person not to work on some days. It holds neither a reason nor a balance. Only the approval makes an
/// <see cref="Absence"/>, and the plan reads nothing but that (ADR-0061).
/// </summary>
public sealed class LeaveRequest : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    /// <summary>The first day, in the time zones of the sites of the person.</summary>
    public required DateOnly FirstDay { get; init; }

    /// <summary>The last day. It belongs to the leave.</summary>
    public required DateOnly LastDay { get; init; }

    public LeaveStatus Status { get; set; }

    /// <summary>Set exactly while the leave is approved.</summary>
    public Guid? AbsenceId { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    /// <summary>Ends the leave without an absence.</summary>
    internal void Close(LeaveStatus status)
    {
        Status = status;
        AbsenceId = null;
        Version++;
    }
}
