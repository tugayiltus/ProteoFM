using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Which last controls a person can know of, and which ones have no result.</summary>
internal static class LastControlQueries
{
    /// <summary>Holds a control, so that nobody else assigns, repeats or cancels it. Comes after the lock of the work.</summary>
    public static Task LockLastControlAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT 1 FROM org.last_controls WHERE id = {id} FOR UPDATE", cancellationToken);

    /// <summary>Without those of work in a sensitive category whose teams the person does not belong to.</summary>
    public static IQueryable<LastControl> LastControlsKnownTo(this ProteoDbContext context, Guid userId)
    {
        var works = context.WorkOrders.WithoutForeignSensitive(context, userId);
        return context.LastControls.Where(row => works.Any(work => work.Id == row.WorkOrderId));
    }

    /// <summary>Neither cancelled nor handed in.</summary>
    public static IQueryable<LastControl> WithoutResult(this IQueryable<LastControl> rows, ProteoDbContext context) =>
        rows.Where(row => row.CancelledAt == null && !context.Inspections.Any(
            form => form.LastControlId == row.Id && form.Status == InspectionStatus.HandedIn));
}
