using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.FieldRules;

internal static class FieldRuleRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Changed() => new(RejectionKind.Conflict, "version.conflict");

    public static RejectedException HasFaults() => new(RejectionKind.Conflict, "field_rule.has_faults");

    public static RejectedException NoCenter() => new(RejectionKind.Mismatch, "field_rule.place_no_center");

    public static RejectedException WrongPositionTime() => new(RejectionKind.Mismatch, "field_rule.position_time");

    public static RejectedException OwnException() => new(RejectionKind.Conflict, "field_rule.own_exception");

    public static RejectedException NoLivePicture() =>
        new(RejectionKind.Mismatch, "field_rule.live_picture_required");

    public static RejectedException UnitNotConfirmed() =>
        new(RejectionKind.Mismatch, "field_rule.unit_not_confirmed");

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

    public static void CheckCoordinate(
        this Dictionary<string, string[]> errors, string field, double value, double largest)
    {
        // Not a number is not within the limits either.
        if (!(Math.Abs(value) <= largest))
        {
            errors[field] = ["not_supported"];
        }
    }

    /// <summary>A field that is missing although the condition needs it, or that says something it does not ask for.</summary>
    public static void CheckGiven(this Dictionary<string, string[]> errors, string field, bool isNeeded, bool isGiven)
    {
        if (isNeeded != isGiven)
        {
            errors[field] = [isNeeded ? "required" : "not_supported"];
        }
    }
}
