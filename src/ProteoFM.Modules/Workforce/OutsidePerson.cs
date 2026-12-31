using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>What an outside system says about a period of a person. It never says why.</summary>
public enum OutsideState
{
    /// <summary>The person is there.</summary>
    Available,

    /// <summary>The person is not there.</summary>
    Away,

    /// <summary>The outside system took the entry back.</summary>
    Withdrawn,
}

/// <summary>Whether a planner has to look at an entry.</summary>
public enum OutsideReview
{
    /// <summary>The entry fits our own plan.</summary>
    None,

    /// <summary>The entry does not fit, and nobody has decided. Until then it only takes time or a proof away.</summary>
    Open,

    /// <summary>A planner lets the entry count.</summary>
    Accepted,

    /// <summary>A planner decided that our own plan counts and not the entry.</summary>
    Ignored,
}

/// <summary>What of our own plan an entry does not fit.</summary>
public enum OutsideConflictReason
{
    /// <summary>The person is away in a shift.</summary>
    Shift,

    /// <summary>The person is there although our plan has them away.</summary>
    Leave,

    /// <summary>Nobody has decided about a leave of the person in this time.</summary>
    LeaveRequest,

    /// <summary>The proof of a skill holds for other days than ours.</summary>
    Qualification,
}

/// <summary>
/// The number that an outside system uses for one of our people. Without it nothing that the system sends finds a person
/// (ADR-0081). It never changes: a wrong one is taken away with everything that came through it.
/// </summary>
public sealed class OutsidePerson : ITenantOwned
{
    internal const string Subject = "outside_person";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string SourceSystem { get; init; }

    public required string OutsideId { get; init; }

    public required Guid MembershipId { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>What every entry of an outside system about a person has. Our own shifts, leaves and proofs stay as they are.</summary>
public abstract class OutsideEntry : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid OutsidePersonId { get; init; }

    public required Guid MembershipId { get; init; }

    public required string SourceSystem { get; init; }

    /// <summary>The key of the record in the outside system.</summary>
    public required string RecordKey { get; init; }

    public OutsideReview Review { get; private set; }

    /// <summary>Set exactly while the entry has or had to be looked at.</summary>
    public OutsideConflictReason? Conflict { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>When the newest content came.</summary>
    public required DateTimeOffset ReceivedAt { get; set; }

    /// <summary>From 1 on, because every new content is judged.</summary>
    public int Version { get; private set; }

    /// <summary>Starts the look at new content. A decision about the content before does not count for it.</summary>
    public void Judge(OutsideConflictReason? conflict)
    {
        (Review, Conflict) = (conflict is null ? OutsideReview.None : OutsideReview.Open, conflict);
        (DecidedBy, DecidedAt) = (null, null);
        Version++;
    }

    public void Decide(bool isAccepted, Guid userId, DateTimeOffset now)
    {
        Review = isAccepted ? OutsideReview.Accepted : OutsideReview.Ignored;
        (DecidedBy, DecidedAt) = (userId, now);
        Version++;
    }
}

/// <summary>A period in which a person is there or away, from an outside system.</summary>
public sealed class OutsideAvailability : OutsideEntry
{
    internal const string Subject = "outside_availability";

    public required DateTimeOffset StartsAt { get; set; }

    public required DateTimeOffset EndsAt { get; set; }

    public required OutsideState State { get; set; }
}

/// <summary>The proof of a skill, from an outside system. The document itself stays there.</summary>
public sealed class OutsideCertificate : OutsideEntry
{
    internal const string Subject = "outside_certificate";

    public required Guid SkillId { get; set; }

    public required DateOnly ValidFrom { get; set; }

    /// <summary>The last day. Empty: it does not end.</summary>
    public required DateOnly? ValidUntil { get; set; }

    /// <summary>The outside system took the proof back.</summary>
    public required bool IsWithdrawn { get; set; }
}
