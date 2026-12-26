using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Cleaning;

/// <summary>What happened in a zone in one shift. A round counts on the day on which it begins.</summary>
/// <param name="Shift">What the program called the time when the round was made.</param>
/// <param name="Rounds">The ordinary rounds.</param>
/// <param name="CompleteRounds">Those of them in which every place was cleaned.</param>
/// <param name="Planned">The places of the ordinary rounds.</param>
/// <param name="Done">Those of them that were cleaned in that round.</param>
/// <param name="MadeUp">The places that were cleaned in a round that makes up for places left out.</param>
/// <param name="CleanedAgain">The places that were cleaned again after the check of the supervisor.</param>
public sealed record CleaningReportRow(
    Guid FacilityId, string FacilityName, Guid ZoneId, string ZoneName, string Shift, int Rounds, int CompleteRounds,
    int Planned, int Done, int MadeUp, int CleanedAgain);

/// <summary>Counts the cleaning of the facilities whose reports the person may see.</summary>
public sealed class CleaningReport(ProteoDbContext context, OrganizationAccess access, TimeProvider clock)
{
    /// <param name="period">Whole days in the time zone of each facility.</param>
    public Task<IReadOnlyList<CleaningReportRow>> ReadAsync(
        ActiveSession active, Guid? facilityId, WorkPeriod period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(period);
        return access.ExecuteAsync<IReadOnlyList<CleaningReportRow>>(active, Permission.ViewReports, async (scope, token) =>
        {
            var allowed = scope.FacilityIds;
            var facilities = await context.Facilities
                .Where(row => (allowed == null || allowed.Contains(row.Id))
                    && (facilityId == null || row.Id == facilityId))
                .Select(row => new { row.Id, row.Name, row.TimeZone }).ToListAsync(token);
            var now = clock.GetUtcNow();
            var counts = new List<Count>();
            foreach (var zone in facilities.GroupBy(row => row.TimeZone, row => row.Id))
            {
                var (start, end) = period.In(zone.Key, now);
                counts.AddRange(await CountAsync([.. zone], start, end, token));
            }

            var names = facilities.ToDictionary(row => row.Id, row => row.Name);
            var zoneIds = counts.ConvertAll(row => row.ZoneId);
            var zones = await context.Locations.Where(row => zoneIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, token);
            return
            [
                .. counts.GroupBy(row => (row.FacilityId, row.ZoneId, row.Shift)).Select(group =>
                {
                    var plain = group.Where(row => row.Repeats is null).ToList();
                    return new CleaningReportRow(
                        group.Key.FacilityId, names[group.Key.FacilityId], group.Key.ZoneId, zones[group.Key.ZoneId],
                        group.Key.Shift, plain.Sum(row => row.Rounds), plain.Sum(row => row.CompleteRounds),
                        plain.Sum(row => row.Places), plain.Sum(row => row.Cleaned),
                        group.Where(row => row.Repeats is CleaningRepeat.MakeUp or CleaningRepeat.NotStarted)
                            .Sum(row => row.Cleaned),
                        group.Where(row => row.Repeats == CleaningRepeat.CleanAgain).Sum(row => row.Cleaned));
                }).OrderBy(row => row.FacilityName, StringComparer.Ordinal)
                    .ThenBy(row => row.ZoneName, StringComparer.Ordinal).ThenBy(row => row.Shift, StringComparer.Ordinal),
            ];
        }, cancellationToken);
    }

    private async Task<List<Count>> CountAsync(
        List<Guid> facilityIds, DateTimeOffset start, DateTimeOffset end, CancellationToken cancellationToken)
    {
        var rounds =
            from cleaning in context.CleaningRounds
            join round in context.InspectionRounds on cleaning.RoundId equals round.Id
            where facilityIds.Contains(round.FacilityId) && round.StartsAt >= start && round.StartsAt < end
            select new { round.Id, round.FinishedAt, cleaning.FacilityId, cleaning.ZoneId, cleaning.Shift, cleaning.Repeats };
        var whole = await rounds.GroupBy(row => new { row.FacilityId, row.ZoneId, row.Shift, row.Repeats })
            .Select(group => new
            {
                group.Key,
                Rounds = group.Count(),
                Complete = group.Count(row => row.FinishedAt != null && !context.InspectionRoundCheckpoints.Any(
                    stop => stop.RoundId == row.Id && stop.Outcome != null)),
            }).ToListAsync(cancellationToken);
        var places = await (
            from row in rounds
            join stop in context.InspectionRoundCheckpoints on row.Id equals stop.RoundId
            group stop by new { row.FacilityId, row.ZoneId, row.Shift, row.Repeats } into stops
            select new
            {
                stops.Key,
                Places = stops.Count(),
                Cleaned = stops.Count(stop => context.Inspections.Any(
                    one => one.RoundCheckpointId == stop.Id && one.Status == InspectionStatus.HandedIn)),
            }).ToDictionaryAsync(row => row.Key, cancellationToken);
        return whole.ConvertAll(row => new Count(
            row.Key.FacilityId, row.Key.ZoneId, row.Key.Shift, row.Key.Repeats, row.Rounds, row.Complete,
            places[row.Key].Places, places[row.Key].Cleaned));
    }

    private sealed record Count(
        Guid FacilityId, Guid ZoneId, string Shift, CleaningRepeat? Repeats, int Rounds, int CompleteRounds, int Places,
        int Cleaned);
}
