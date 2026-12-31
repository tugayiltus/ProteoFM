using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Security;

/// <summary>How fast incidents were answered. An incident counts on the day on which it was recorded.</summary>
/// <param name="Open">Those that are not closed yet.</param>
/// <param name="AverageMinutes">From the record to the first answer. Empty when none was answered.</param>
/// <param name="LongestMinutes">The same for the slowest answer.</param>
public sealed record IncidentReportRow(
    Guid FacilityId, string FacilityName, IncidentSeverity Severity, int Incidents, int Answered, int Open,
    double? AverageMinutes, double? LongestMinutes);

/// <summary>
/// Counts the incidents of the facilities where the person may see the reports and open the incidents. The number alone says
/// that something happened, so it takes both rights.
/// </summary>
public sealed class IncidentReport(ProteoDbContext context, OrganizationAccess access, TimeProvider clock)
{
    /// <param name="period">Whole days in the time zone of each facility.</param>
    public Task<IReadOnlyList<IncidentReportRow>> ReadAsync(
        ActiveSession active, Guid? facilityId, WorkPeriod period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(period);
        return access.ExecuteForMemberAsync<IReadOnlyList<IncidentReportRow>>(active, async (grants, token) =>
        {
            var reports = grants.Require(Permission.ViewReports).FacilityIds;
            var incidents = grants.Require(Permission.HandleIncidents).FacilityIds;
            var facilities = await context.Facilities
                .Where(row => (reports == null || reports.Contains(row.Id))
                    && (incidents == null || incidents.Contains(row.Id)) && (facilityId == null || row.Id == facilityId))
                .Select(row => new { row.Id, row.Name, row.TimeZone }).ToListAsync(token);
            var now = clock.GetUtcNow();
            var names = facilities.ToDictionary(row => row.Id, row => row.Name);
            var rows = new List<IncidentReportRow>();
            foreach (var zone in facilities.GroupBy(row => row.TimeZone, row => row.Id))
            {
                var (start, end) = period.In(zone.Key, now);
                rows.AddRange(await CountAsync([.. zone], names, start, end, token));
            }

            return
            [
                .. rows.OrderBy(row => row.FacilityName, StringComparer.Ordinal).ThenBy(row => row.FacilityId)
                    .ThenByDescending(row => row.Severity),
            ];
        }, cancellationToken);
    }

    private async Task<IEnumerable<IncidentReportRow>> CountAsync(
        List<Guid> facilityIds, Dictionary<Guid, string> names, DateTimeOffset start, DateTimeOffset end,
        CancellationToken cancellationToken)
    {
        var found = await context.SecurityIncidents
            .Where(row => facilityIds.Contains(row.FacilityId) && row.ReportedAt >= start && row.ReportedAt < end)
            .Select(row => new { row.FacilityId, row.Severity, row.State, row.ReportedAt, row.FirstResponseAt })
            .ToListAsync(cancellationToken);
        return found.GroupBy(row => new { row.FacilityId, row.Severity }).Select(group =>
        {
            var minutes = group.Select(row => (row.FirstResponseAt - row.ReportedAt)?.TotalMinutes).OfType<double>().ToList();
            return new IncidentReportRow(
                group.Key.FacilityId, names[group.Key.FacilityId], group.Key.Severity, group.Count(), minutes.Count,
                group.Count(row => row.State != IncidentState.Closed), minutes.Count == 0 ? null : minutes.Average(),
                minutes.Count == 0 ? null : minutes.Max());
        });
    }
}
