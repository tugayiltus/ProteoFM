using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Inspections;

internal static class InspectionQueries
{
    /// <summary>
    /// Holds an open inspection until the transaction ends, so that its answers, its evidence and its state stay as they are.
    /// Whoever needs its work too takes the work first.
    /// </summary>
    public static Task LockInspectionAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.inspections WHERE id = {id} FOR UPDATE", cancellationToken);
}
