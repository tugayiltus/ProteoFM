using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Findings;

internal static class FindingRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    public static RejectedException Outdated() => new(RejectionKind.Conflict, "version.conflict");

    /// <summary>Somebody has already taken the finding to a state that does not allow the action.</summary>
    public static RejectedException WrongState() => new(RejectionKind.Conflict, "finding.wrong_state");

    /// <summary>The chosen place, asset, work or person does not exist, is inactive or does not fit there.</summary>
    public static RejectedException WrongTarget(string field) => new(RejectionKind.Mismatch, "finding.wrong_target")
    {
        Errors = new Dictionary<string, string[]> { [field] = ["not_supported"] },
    };

    /// <summary>The organization has no work type in use.</summary>
    public static RejectedException NoWorkType() => new(RejectionKind.Conflict, "finding.no_work_type");

    /// <summary>The corrective work is neither delivered nor finished.</summary>
    public static RejectedException OrderOpen() => new(RejectionKind.Conflict, "finding.order_open");

    /// <summary>Whoever corrected it, or is responsible for that, cannot verify it.</summary>
    public static RejectedException NotIndependent() => new(RejectionKind.Forbidden, "finding.not_independent");

    /// <summary>The severity of a critical question cannot be lowered.</summary>
    public static RejectedException CriticalQuestion() => new(RejectionKind.Mismatch, "finding.critical_question");
}
