using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Findings;

internal static class FindingQueries
{
    /// <summary>
    /// Holds a finding until the transaction ends. Whoever needs its work or its inspection too takes these first.
    /// </summary>
    public static Task LockFindingAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT 1 FROM org.findings WHERE id = {id} FOR UPDATE", cancellationToken);
}
