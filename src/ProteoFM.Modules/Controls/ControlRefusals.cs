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

    /// <summary>The plan is out of use.</summary>
    public static RejectedException Inactive() => new(RejectionKind.Conflict, "control.inactive");
}
