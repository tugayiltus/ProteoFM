using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

internal static class SecurityRefusals
{
    /// <summary>Only one handover of a facility waits at a time.</summary>
    public const string HandoverOpen = "security.handover_open";

    /// <summary>The same answer for a record that does not exist and for one that the person may not open.</summary>
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>The incident is not in the state in which this step is possible.</summary>
    public static RejectedException WrongState() => new(RejectionKind.Conflict, "incident.wrong_state");

    /// <summary>Whoever recorded or answered an incident does not review it.</summary>
    public static RejectedException OwnReview() => new(RejectionKind.Conflict, "incident.own_review");

    public static RejectedException TooManyFiles() => new(RejectionKind.Conflict, "incident.too_many_files");

    public static RejectedException Changed() => new(RejectionKind.Conflict, "version.conflict");

    /// <summary>The handover was accepted or withdrawn.</summary>
    public static RejectedException HandoverOver() => new(RejectionKind.Conflict, "security.handover_over");

    /// <summary>The receiver has not seen every incident that is open now.</summary>
    public static RejectedException HandoverChanged() => new(RejectionKind.Conflict, "security.handover_changed");

    /// <summary>The visitor was signed out before.</summary>
    public static RejectedException VisitorLeft() => new(RejectionKind.Conflict, "visitor.left");

    public static RejectedException Wrong(string field) => FieldChecks.NotSupported(field);
}
