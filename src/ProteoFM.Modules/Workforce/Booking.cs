using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>
/// The time of a person for one piece of work, inside one shift. The person is always the one who has the work. The
/// database refuses two bookings of one person that overlap (ADR-0052).
/// </summary>
public sealed class Booking : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid MembershipId { get; set; }

    public required DateTimeOffset StartsAt { get; set; }

    public required DateTimeOffset EndsAt { get; set; }

    public required Guid ShiftId { get; set; }

    /// <summary>The day on which the shift starts, also when the booking lies after midnight.</summary>
    public required DateOnly ShiftOn { get; set; }

    /// <summary>True when the assistant made it and no planner has moved it.</summary>
    public required bool IsAutomatic { get; set; }

    /// <summary>Set when the booking does not count any more. Its time is free again.</summary>
    public DateTimeOffset? ReleasedAt { get; set; }

    /// <summary>Empty for the assistant.</summary>
    public required Guid? CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>Work that went from one shift to another, with the reason. It is only added.</summary>
public sealed class ShiftHandover : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>The booking that ended.</summary>
    public required Guid FromBookingId { get; init; }

    /// <summary>The booking that began.</summary>
    public required Guid ToBookingId { get; init; }

    /// <summary>Who had the work before.</summary>
    public required Guid FromMembershipId { get; init; }

    public required Guid ToMembershipId { get; init; }

    public required string Reason { get; init; }

    /// <summary>What the next person has to know.</summary>
    public string? Note { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
