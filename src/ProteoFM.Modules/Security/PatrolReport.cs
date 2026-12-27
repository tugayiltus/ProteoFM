using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Security;

/// <summary>How a route was kept. A patrol counts on the day on which its time begins.</summary>
/// <param name="RouteName">The present name of the route.</param>
/// <param name="Points">The points of the patrols.</param>
/// <param name="InTime">Those of them that somebody visited before the time of the patrol was over.</param>
/// <param name="Late">Those that somebody visited after that.</param>
/// <param name="Missed">Those that nobody visited, in patrols that are over. The rest is still open.</param>
public sealed record PatrolReportRow(
    Guid FacilityId, string FacilityName, Guid ProgramId, string RouteName, int Patrols, int Points, int InTime, int Late,
    int Missed);

/// <summary>Counts the patrols of the facilities whose reports the person may see.</summary>
public sealed class PatrolReport(ProteoDbContext context, OrganizationAccess access, TimeProvider clock)
{
    /// <param name="period">Whole days in the time zone of each facility.</param>
    public Task<IReadOnlyList<PatrolReportRow>> ReadAsync(
        ActiveSession active, Guid? facilityId, WorkPeriod period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(period);
        return access.ExecuteAsync<IReadOnlyList<PatrolReportRow>>(active, Permission.ViewReports, async (scope, token) =>
        {
            var allowed = scope.FacilityIds;
            var facilities = await context.Facilities
                .Where(row => (allowed == null || allowed.Contains(row.Id)) && (facilityId == null || row.Id == facilityId))
                .Select(row => new { row.Id, row.Name, row.TimeZone }).ToListAsync(token);
            var now = clock.GetUtcNow();
            var names = facilities.ToDictionary(row => row.Id, row => row.Name);
            var rows = new List<PatrolReportRow>();
            foreach (var zone in facilities.GroupBy(row => row.TimeZone, row => row.Id))
            {
                var (start, end) = period.In(zone.Key, now);
                rows.AddRange(await CountAsync([.. zone], names, start, end, token));
            }

            return
            [
                .. rows.OrderBy(row => row.FacilityName, StringComparer.Ordinal)
                    .ThenBy(row => row.RouteName, StringComparer.Ordinal).ThenBy(row => row.ProgramId),
            ];
        }, cancellationToken);
    }

    private async Task<List<PatrolReportRow>> CountAsync(
        List<Guid> facilityIds, Dictionary<Guid, string> names, DateTimeOffset start, DateTimeOffset end,
        CancellationToken cancellationToken)
    {
        var points =
            from patrol in context.PatrolRounds
            join round in context.InspectionRounds on patrol.RoundId equals round.Id
            where facilityIds.Contains(round.FacilityId) && round.StartsAt >= start && round.StartsAt < end
            join stop in context.InspectionRoundCheckpoints on round.Id equals stop.RoundId
            from visit in context.PatrolVisits.Where(row => row.CheckpointId == stop.Id).DefaultIfEmpty()
            from miss in context.PatrolMisses.Where(row => row.CheckpointId == stop.Id).DefaultIfEmpty()
            select new
            {
                round.FacilityId,
                round.ProgramId,
                stop.RoundId,
                round.DueAt,
                VisitedAt = (DateTimeOffset?)visit!.VisitedAt,
                RaisedAt = (DateTimeOffset?)miss!.RaisedAt,
            };
        var counts = await points.GroupBy(row => new { row.FacilityId, row.ProgramId }).Select(group => new
        {
            group.Key,
            Patrols = group.Select(row => row.RoundId).Distinct().Count(),
            Points = group.Count(),
            InTime = group.Count(row => row.VisitedAt < row.DueAt),
            Late = group.Count(row => row.VisitedAt >= row.DueAt),
            Missed = group.Count(row => row.VisitedAt == null && row.RaisedAt != null),
        }).ToListAsync(cancellationToken);
        var ids = counts.ConvertAll(row => row.Key.ProgramId);
        var routes = await context.InspectionPrograms.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return counts.ConvertAll(row => new PatrolReportRow(
            row.Key.FacilityId, names[row.Key.FacilityId], row.Key.ProgramId, routes[row.Key.ProgramId], row.Patrols, row.Points,
            row.InTime, row.Late, row.Missed));
    }
}
