using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assistance;

internal static class AnalysisQueries
{
    /// <summary>How long a run that became no note is kept (ADR-0085).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(180);

    /// <summary>Holds the run until the transaction ends.</summary>
    public static Task LockAnalysisAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.analysis_runs WHERE id = {id} FOR UPDATE", cancellationToken);

    /// <summary>Deletes what is no note. One that is accepted at the same moment stays.</summary>
    /// <returns>The number of deleted runs.</returns>
    public static Task<int> RemoveAsync(this IQueryable<AnalysisRun> runs, CancellationToken cancellationToken) =>
        runs.Where(row => row.Decision != InsightDecision.Accepted).ExecuteDeleteAsync(cancellationToken);
}
