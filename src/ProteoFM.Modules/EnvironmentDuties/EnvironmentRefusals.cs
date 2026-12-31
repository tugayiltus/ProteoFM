using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.EnvironmentDuties;

internal static class EnvironmentRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    public static RejectedException Outdated() => new(RejectionKind.Conflict, "version.conflict");

    /// <summary>The last day has passed. A new obligation goes on.</summary>
    public static RejectedException Ended() => new(RejectionKind.Conflict, "environment.ended");

    /// <summary>The newest version of the form has no number in the unit of the obligation at this place any more.</summary>
    public static RejectedException FormChanged() => new(RejectionKind.Conflict, "environment.form_changed");

    /// <summary>The period has its record, and that never changes.</summary>
    public static RejectedException AlreadyRecorded() => new(RejectionKind.Conflict, "environment.already_recorded");

    /// <summary>Limits wait for a decision. New ones come after it.</summary>
    public static RejectedException DraftWaits() => new(RejectionKind.Conflict, "environment.draft_waits");

    /// <summary>Somebody has approved or refused these limits.</summary>
    public static RejectedException AlreadyDecided() => new(RejectionKind.Conflict, "environment.already_decided");

    /// <summary>Whoever wrote the limits cannot decide about them.</summary>
    public static RejectedException OwnLimits() => new(RejectionKind.Conflict, "environment.own_limits");

    /// <summary>The document has a renewal.</summary>
    public static RejectedException AlreadyRenewed() => new(RejectionKind.Conflict, "environment.already_renewed");
}
