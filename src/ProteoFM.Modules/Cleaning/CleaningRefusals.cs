using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Cleaning;

internal static class CleaningRefusals
{
    /// <summary>The code is unknown, revoked, or of another place. The answer does not tell which.</summary>
    public static RejectedException WrongPlace() => new(RejectionKind.Mismatch, "cleaning.wrong_place");

    /// <summary>Nobody has read the label of the place yet.</summary>
    public static RejectedException NotConfirmed() => new(RejectionKind.Conflict, "cleaning.not_confirmed");

    /// <summary>A place of a cleaning round is cleaned or left out. It is never without meaning.</summary>
    public static RejectedException OnlyLeftOut() => new(RejectionKind.Mismatch, "cleaning.only_left_out");

    /// <summary>The version that the round took does not ask for a photo before and one after the work.</summary>
    public static RejectedException NoPhotos() => new(RejectionKind.Mismatch, "cleaning.no_photos");

    /// <summary>The round is not finished, or somebody has checked it.</summary>
    public static RejectedException NotToCheck() => new(RejectionKind.Conflict, "cleaning.not_to_check");

    /// <summary>Whoever cleaned in the round does not check it.</summary>
    public static RejectedException OwnWork() => new(RejectionKind.Forbidden, "cleaning.own_work");

    /// <summary>Open work already follows from what was wrong at this place.</summary>
    public static RejectedException WorkExists() => new(RejectionKind.Conflict, "cleaning.work_exists");
}
