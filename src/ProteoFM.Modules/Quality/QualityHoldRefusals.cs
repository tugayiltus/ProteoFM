using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Quality;

internal static class QualityHoldRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>The decision about the batch stands and is not taken twice.</summary>
    public static RejectedException Decided() => new(RejectionKind.Conflict, AlreadyDecided);

    /// <summary>Nobody has confirmed yet that the batch stands apart, so it cannot be released.</summary>
    public static RejectedException NotIsolated() => new(RejectionKind.Conflict, "quality_hold.not_isolated");

    public static RejectedException IsolatedBefore() => new(RejectionKind.Conflict, AlreadyIsolated);

    public const string AlreadyDecided = "quality_hold.decided";

    public const string AlreadyIsolated = "quality_hold.already_isolated";
}
