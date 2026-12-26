using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Findings;

/// <summary>
/// The rule for findings of work in a sensitive category. It only takes away, like the one for the work itself
/// (<see cref="SensitiveWork"/>).
/// </summary>
internal static class SensitiveFindings
{
    /// <summary>
    /// Leaves out the findings of work that this person may not read because of its category. Whoever is responsible for the
    /// finding or has its corrective work keeps it, because they cannot correct what they do not know.
    /// </summary>
    public static IQueryable<Finding> WithoutForeignSensitive(
        this IQueryable<Finding> rows, ProteoDbContext context, Guid userId)
    {
        var works = context.WorkOrders.WithoutForeignSensitive(context, userId);
        var mine = context.MembershipsOf(userId);
        return rows.Where(row => row.WorkOrderId == null || works.Any(work => work.Id == row.WorkOrderId)
            || mine.Any(id => id == row.ResponsibleId)
            || context.WorkOrders.Any(
                work => work.Id == row.CorrectiveWorkOrderId && mine.Any(id => id == work.AssigneeId)));
    }
}
