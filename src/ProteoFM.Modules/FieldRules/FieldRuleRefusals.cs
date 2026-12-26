using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.FieldRules;

internal static class FieldRuleRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Changed() => new(RejectionKind.Conflict, "version.conflict");

    public static RejectedException HasFaults() => new(RejectionKind.Conflict, "field_rule.has_faults");

    /// <summary>Names the conditions and the categories that contradict each other.</summary>
    public static RejectedException Conflicts(IReadOnlyList<FieldRuleFault> faults) =>
        new(RejectionKind.Conflict, "field_rule.conflicts")
        {
            Errors = new Dictionary<string, string[]>
            {
                ["conditions"] = [.. faults.Select(fault => fault.ConditionId.ToString()).Distinct()],
                ["categories"] = [.. faults.Select(fault => fault.CategoryName!).Distinct()],
            },
        };
}
