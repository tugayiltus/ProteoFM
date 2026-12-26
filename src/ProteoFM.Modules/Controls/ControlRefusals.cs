using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Controls;

internal static class ControlRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    public static RejectedException Outdated() => new(RejectionKind.Conflict, "version.conflict");

    /// <summary>The asset or person does not exist, is inactive or does not fit there.</summary>
    public static RejectedException WrongTarget(string field) => new(RejectionKind.Mismatch, "control.wrong_target")
    {
        Errors = new Dictionary<string, string[]> { [field] = ["not_supported"] },
    };

    /// <summary>The person had a part in the work that the control looks at, or in a finding of it.</summary>
    public static RejectedException NotIndependent() => new(RejectionKind.Conflict, "control.not_independent");

    /// <summary>Somebody has the last control, or it is over.</summary>
    public static RejectedException AlreadyAssigned() => new(RejectionKind.Conflict, "control.already_assigned");

    /// <summary>The correction of a failed last control does not say what keeps it from happening again.</summary>
    public static RejectedException PreventionRequired() => new(RejectionKind.Mismatch, "control.prevention_required")
    {
        Errors = new Dictionary<string, string[]> { ["prevention"] = ["required"] },
    };

    /// <summary>The plan is out of use.</summary>
    public static RejectedException Inactive() => new(RejectionKind.Conflict, "control.inactive");
}
