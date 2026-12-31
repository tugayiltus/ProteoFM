namespace ProteoFM.Modules.LocationSharing;

/// <summary>What the records of the organization say now about somebody who shares positions.</summary>
/// <param name="WorksAtSite">Whether the person is an active technician of the site.</param>
/// <param name="SignedInUntil">The end of the sign-in when nobody uses it any more. Empty when it is gone.</param>
/// <param name="AbsentFrom">The beginning of the first absence since the start.</param>
/// <param name="ShiftEndsAt">The end of the shift as it is planned now. Empty when the person does not work in it.</param>
/// <param name="WithdrawnAt">When the organization ended the collection after the consent.</param>
public sealed record SharingFacts(
    bool WorksAtSite, DateTimeOffset? SignedInUntil, DateTimeOffset? AbsentFrom, DateTimeOffset? ShiftEndsAt,
    DateTimeOffset? WithdrawnAt);

public sealed record SharingEnd(DateTimeOffset At, SharingEndReason Reason);

/// <summary>Decides when nobody may collect positions of a person any more, and how a position is marked.</summary>
public static class SharingRules
{
    /// <summary>A less exact position is still shown, with this mark.</summary>
    public const double InaccurateMeters = 100;

    /// <summary>The clocks of phones are not exact.</summary>
    internal static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The end by the present facts, also when nobody has saved it yet. So a position is refused from the first moment on,
    /// and not only after the next run of the worker.
    /// </summary>
    /// <returns>Null while the person still shares.</returns>
    public static SharingEnd? FindEnd(SharingSession session, SharingFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(facts);
        var planned = facts.ShiftEndsAt ?? now;
        var first = new[]
        {
            new SharingEnd(facts.WithdrawnAt ?? DateTimeOffset.MaxValue, SharingEndReason.PolicyWithdrawn),
            new SharingEnd(facts.WorksAtSite ? DateTimeOffset.MaxValue : now, SharingEndReason.MembershipEnded),
            new SharingEnd(facts.SignedInUntil ?? now, SharingEndReason.SignedOut),
            new SharingEnd(facts.AbsentFrom ?? DateTimeOffset.MaxValue, SharingEndReason.Absent),
            new SharingEnd(planned < session.EndsAt ? planned : session.EndsAt, SharingEndReason.ShiftOver),
        }.MinBy(end => end.At)!;
        return first.At > now ? null
            : first with { At = first.At > session.StartedAt ? first.At : session.StartedAt };
    }

    /// <summary>One late sample is usual. After two, nobody knows where the person is.</summary>
    public static bool IsOld(DateTimeOffset measuredAt, DateTimeOffset seenAt, int samplingSeconds) =>
        seenAt - measuredAt > TimeSpan.FromSeconds(2 * samplingSeconds) + ClockDifference;

    public static bool IsInaccurate(double accuracyMeters) => accuracyMeters > InaccurateMeters;
}
