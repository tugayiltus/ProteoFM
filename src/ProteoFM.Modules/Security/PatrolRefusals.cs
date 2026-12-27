using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

internal static class PatrolRefusals
{
    /// <summary>The code is unknown, revoked, or of another place. The answer does not tell which.</summary>
    public static RejectedException WrongPlace() => new(RejectionKind.Mismatch, "patrol.wrong_place");

    /// <summary>Nobody has read the label of the point yet.</summary>
    public static RejectedException NotConfirmed() => new(RejectionKind.Conflict, "patrol.not_confirmed");

    /// <summary>A point of a patrol is visited or left out. It is never without meaning.</summary>
    public static RejectedException OnlyLeftOut() => new(RejectionKind.Mismatch, "patrol.only_left_out");
}
