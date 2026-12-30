using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.LocationSharing;

/// <summary>Why a person does not share a position any more.</summary>
public enum SharingEndReason
{
    /// <summary>The person has stopped it.</summary>
    Stopped,

    /// <summary>The shift is over, or the person does not work in it any more.</summary>
    ShiftOver,

    /// <summary>An absence has begun.</summary>
    Absent,

    /// <summary>The person is no technician of the site any more.</summary>
    MembershipEnded,

    /// <summary>The sign-in that shared the position is over.</summary>
    SignedOut,

    /// <summary>The organization has ended the collection.</summary>
    PolicyWithdrawn,
}

/// <summary>
/// The time in which one person shares positions from one device, within one shift. It holds no position itself, so it can
/// stay longer than the positions, together with the names of those who looked.
/// </summary>
public sealed class SharingSession : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ShiftId { get; init; }

    /// <summary>The day on which the shift starts.</summary>
    public required DateOnly ShiftOn { get; init; }

    /// <summary>The end of the shift as it was at the start. A shift that gets longer later does not share more.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>The sign-in of the device that shares. Only this one can send positions.</summary>
    public required Guid SignInId { get; init; }

    /// <summary>The decision of the organization that the person has agreed to.</summary>
    public required int PolicyNumber { get; set; }

    public required DateTimeOffset ConsentedAt { get; set; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>The start, or the last time at which a break ended or the person agreed again. Older positions are refused.</summary>
    public required DateTimeOffset ActiveSince { get; set; }

    public DateTimeOffset? PausedAt { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public SharingEndReason? EndReason { get; set; }

    public DateTimeOffset? KeepUntil { get; set; }
}

/// <summary>One position that a person has shared.</summary>
public sealed class SharingPoint : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid SessionId { get; init; }

    public required DateTimeOffset MeasuredAt { get; init; }

    public required double Latitude { get; init; }

    public required double Longitude { get; init; }

    public required double AccuracyMeters { get; init; }

    public required DateTimeOffset ReceivedAt { get; init; }

    public required DateTimeOffset KeepUntil { get; init; }
}

/// <summary>
/// One person has looked at the shared position of another. Looks within a few minutes count together, because an open map
/// reads again and again.
/// </summary>
public sealed class SharingLook : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid SessionId { get; init; }

    public required Guid ViewerId { get; init; }

    /// <summary>The beginning of the minutes that count together.</summary>
    public required DateTimeOffset SlotStart { get; init; }

    public required DateTimeOffset FirstAt { get; init; }

    public required DateTimeOffset LastAt { get; init; }

    public required int Count { get; init; }
}
