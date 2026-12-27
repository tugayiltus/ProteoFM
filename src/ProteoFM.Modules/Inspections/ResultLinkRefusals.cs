using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Inspections;

internal static class ResultLinkRefusals
{
    /// <summary>An open or a cancelled inspection has no result yet.</summary>
    public static RejectedException NotHandedIn() => new(RejectionKind.Conflict, "result_link.not_handed_in");

    /// <summary>The work belongs to a sensitive category, so only its teams read about it.</summary>
    public static RejectedException Sensitive() => new(RejectionKind.Conflict, "result_link.sensitive");

    /// <summary>It was withdrawn before.</summary>
    public static RejectedException Closed() => new(RejectionKind.Conflict, "result_link.closed");

    /// <summary>The one answer to a recipient, whatever is wrong. It does not tell whether the link ever existed.</summary>
    public static RejectedException Invalid() => new(RejectionKind.Invalid, "result_link.invalid");
}
