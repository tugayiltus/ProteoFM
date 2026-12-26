using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.FieldRules;

/// <summary>
/// The one place that compares the rules of a type of work with those of the categories. A category that gets more rules
/// is compared here too.
/// </summary>
public static class FieldRuleConflicts
{
    /// <summary>
    /// A category that asks for a photo takes any photo. A live picture at the same delivery would be a second standard for
    /// it, so nobody could say which one counts.
    /// </summary>
    public static IEnumerable<FieldRuleFault> Find(
        IReadOnlyList<FieldCondition> conditions, IReadOnlyList<RequestCategory> activeCategories) =>
        from condition in conditions
        where condition is { Kind: FieldConditionKind.LivePicture, Stage: FieldStage.HandIn }
        from category in activeCategories
        where category.RequiresPhoto
        select new FieldRuleFault(
            FieldRuleFaultKind.CategoryConflict, condition.Id, CategoryId: category.Id, CategoryName: category.Name);
}
