namespace ProteoFM.Modules.WorkOrders;

/// <summary>What the rules look at.</summary>
/// <param name="FacilityId">The facility.</param>
/// <param name="CategoryId">The category.</param>
/// <param name="DefinitionId">The service, when the request has a form.</param>
/// <param name="AssetId">The asset, when one is named. It belongs to the facility.</param>
/// <param name="DepartmentIds">The departments of the person who asks.</param>
/// <param name="Answers">The answers in the form.</param>
public sealed record RoutingFacts(
    Guid FacilityId, Guid? CategoryId, Guid? DefinitionId, Guid? AssetId, IReadOnlyCollection<Guid> DepartmentIds,
    IReadOnlyCollection<RequestAnswer> Answers);

/// <summary>Finds the rule for a request and compares rules with each other, without a database.</summary>
public static class RoutingDecision
{
    /// <summary>
    /// The rule that decides: the most specific one that fits, then the one with the lowest order. The preview and a new
    /// request both ask here, so they cannot differ.
    /// </summary>
    public static RoutingRule? Pick(IReadOnlyList<RoutingRule> rules, RoutingFacts facts)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(facts);

        // The last word is for rules that want the same, so that the answer never depends on the order of saving.
        return rules.Where(rule => Fits(rule.Conditions, facts)).OrderByDescending(rule => RankOf(rule.Conditions))
            .ThenBy(rule => rule.Order).ThenBy(rule => rule.Id).FirstOrDefault();
    }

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

    private static bool Fits(RoutingConditions conditions, RoutingFacts facts) =>
        (conditions.FacilityId is null || conditions.FacilityId == facts.FacilityId)
        && (conditions.CategoryId is null || conditions.CategoryId == facts.CategoryId)
        && (conditions.DefinitionId is null || conditions.DefinitionId == facts.DefinitionId)
        && (conditions.AssetId is null || conditions.AssetId == facts.AssetId)
        && (conditions.DepartmentId is not { } department || facts.DepartmentIds.Contains(department))
        && (conditions.Answers ?? []).All(wanted => facts.Answers.Any(answer => answer.FieldId == wanted.FieldId
            && (wanted.OptionId is { } option ? answer.OptionIds?.Contains(option) == true : answer.Yes == wanted.Yes)));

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
