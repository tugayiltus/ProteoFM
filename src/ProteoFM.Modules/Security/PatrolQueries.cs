using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Security;

internal static class PatrolQueries
{
    /// <summary>Waits for the sweep that raises the missed points of the patrol. Does nothing for every other round.</summary>
    public static Task LockPatrolRoundAsync(this ProteoDbContext context, Guid roundId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.patrol_rounds WHERE round_id = {roundId} FOR UPDATE", cancellationToken);
}
