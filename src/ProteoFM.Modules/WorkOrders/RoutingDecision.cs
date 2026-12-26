namespace ProteoFM.Modules.WorkOrders;

/// <summary>Compares rules with each other, without a database.</summary>
public static class RoutingDecision
{
    /// <summary>The number of conditions. The rule with more of them is the more specific one.</summary>
    public static int RankOf(RoutingConditions conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        Guid?[] values =
        [
            conditions.FacilityId, conditions.CategoryId, conditions.DefinitionId, conditions.AssetId,
            conditions.DepartmentId,
        ];
        return values.Count(value => value is not null) + (conditions.Answers?.Count ?? 0);
    }

    /// <summary>
    /// The first two rules that could hold for one request, have the same rank and order, and want different things.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="fieldsWithSeveralAnswers">The fields where a person can choose more than one option.</param>
    public static (RoutingRule First, RoutingRule Second)? FindContradiction(
        IReadOnlyList<RoutingRule> rules, IReadOnlySet<Guid> fieldsWithSeveralAnswers)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(fieldsWithSeveralAnswers);
        foreach (var group in rules.GroupBy(rule => (RankOf(rule.Conditions), rule.Order)).Select(group => group.ToList()))
        {
            for (var first = 0; first < group.Count; first++)
            {
                for (var second = first + 1; second < group.Count; second++)
                {
                    if (CanMeet(group[first].Conditions, group[second].Conditions, fieldsWithSeveralAnswers)
                        && !IsSame(group[first].Result, group[second].Result))
                    {
                        return (group[first], group[second]);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Two departments can meet, because one person can belong to both.</summary>
    private static bool CanMeet(RoutingConditions one, RoutingConditions other, IReadOnlySet<Guid> fieldsWithSeveralAnswers) =>
        CanMeet(one.FacilityId, other.FacilityId) && CanMeet(one.CategoryId, other.CategoryId)
        && CanMeet(one.DefinitionId, other.DefinitionId) && CanMeet(one.AssetId, other.AssetId)
        && !(one.Answers ?? []).Any(answer => (other.Answers ?? []).Any(against =>
            answer.FieldId == against.FieldId && answer != against
            && !fieldsWithSeveralAnswers.Contains(answer.FieldId)));

    private static bool CanMeet(Guid? one, Guid? other) => one is null || other is null || one == other;

    private static bool IsSame(RoutingResult one, RoutingResult other) =>
        one.Target == other.Target && one.EstimateMinutes == other.EstimateMinutes
        && (one.Approvers ?? []).SequenceEqual(other.Approvers ?? []);
}
