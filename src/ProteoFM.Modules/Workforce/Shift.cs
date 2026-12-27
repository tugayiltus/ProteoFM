using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>A period of work that a site repeats on some weekdays. One that passes midnight is still one shift (ADR-0052).</summary>
public sealed class Shift : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required string Name { get; set; }

    /// <summary>The minute of the day in the time zone of the site.</summary>
    public required int StartMinute { get; set; }

    /// <summary>An end that is not after the start lies on the next day.</summary>
    public required int EndMinute { get; set; }

    /// <summary>The days on which it starts: 1 is Monday and 7 is Sunday.</summary>
    public required List<int> Weekdays { get; set; }

    /// <summary>A shift out of use offers no time any more. Its bookings stay.</summary>
    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

public sealed class ShiftMember : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ShiftId { get; init; }

    public required Guid MembershipId { get; init; }
}

/// <summary>A period in which a person is not there. Nobody has to say why.</summary>
public sealed class Absence : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    public required DateTimeOffset StartsAt { get; init; }

    public required DateTimeOffset EndsAt { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
