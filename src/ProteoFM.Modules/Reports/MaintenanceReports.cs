using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// The reports about maintenance and assets. The periods come from the calendar and the hours from the reliability figures,
/// so a report and its list can never tell two stories.
/// </summary>
public sealed class MaintenanceReports(
    ProteoDbContext context, MaintenanceCalendar calendar, ReliabilityService reliability, AssetReader assets,
    MeterReader meters)
{
    /// <summary>The share of the periods whose first target was kept. One that is not due yet says nothing.</summary>
    internal async Task<List<ReportFact>> ComplianceAsync(ReportQuestion question, CancellationToken cancellationToken) =>
    [
        .. (await PeriodsAsync(question, cancellationToken))
            .Where(row => row.FirstDueAt < question.Now
                && row.Status is not (MaintenanceStatus.Suspended or MaintenanceStatus.Cancelled))
            .Select(row => FactOf(row, row.IsFirstDueBroken ? 0 : 1)),
    ];

    internal async Task<List<ReportFact>> ComingAsync(ReportQuestion question, CancellationToken cancellationToken) =>
    [
        .. (await PeriodsAsync(question, cancellationToken)).Where(row => row.Status == MaintenanceStatus.Coming)
            .Select(row => FactOf(row, 1)),
    ];

    internal async Task<List<ReportFact>> MissedAsync(ReportQuestion question, CancellationToken cancellationToken) =>
    [
        .. (await PeriodsAsync(question, cancellationToken)).Where(row => row.Status == MaintenanceStatus.Missed)
            .Select(row => FactOf(row, 1)),
    ];

    /// <summary>All running hours against all failures. Without a failure there is no time between two of them.</summary>
    internal Task<List<ReportFact>> BetweenFailuresAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        FiguresAsync(question, figures => (RunningHours(figures), figures.Failures ?? 0), cancellationToken);

    internal Task<List<ReportFact>> AvailabilityAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        FiguresAsync(question, figures => (RunningHours(figures), ObservedHours(figures) ?? 0), cancellationToken);

    internal Task<List<ReportFact>> DowntimeAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        FiguresAsync(question, figures => ((decimal?)figures.UnplannedHours, 1), cancellationToken);

    internal async Task<List<ReportFact>> FailuresAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        var rows = await (
            from asset in Assets(question)
            join downtime in context.Downtimes on asset.Id equals downtime.AssetId
            where !downtime.IsPlanned && downtime.StartedAt >= start && downtime.StartedAt < until
            orderby downtime.Id
            select new
            {
                asset.Id,
                asset.Code,
                asset.Name,
                asset.FacilityId,
                downtime.StartedAt,
                downtime.FailureModeId,
                Cause = context.FailureModes.Where(mode => mode.Id == downtime.FailureModeId)
                    .Select(mode => mode.Name).FirstOrDefault(),
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, NameOf(row.Code, row.Name), row.FacilityId, question.DayAt(row.FacilityId, row.StartedAt), 1)
        {
            AssetId = row.Id,
            Kind = row.Cause is { } cause
                ? new ReportKind($"FailureMode.{row.FailureModeId}", cause)
                : new ReportKind("FailureMode.None"),
        });
    }

    /// <summary>
    /// What a counter rose in the days. A new counter begins again, so each one between two resets is measured by itself: a
    /// reset never counts as use, and never takes any away.
    /// </summary>
    internal async Task<List<ReportFact>> UseAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var facts = new List<ReportFact>();
        var assetId = question.AssetId;
        foreach (var facilityId in question.Sites)
        {
            var (start, until) = (question.StartAt(facilityId), question.EndAt(facilityId));
            var rows = await (
                from meter in meters.Within(question.Scope, facilityId, assetId)
                where meter.Kind == MeterKind.Counter && meter.IsActive
                orderby meter.Id
                select new { meter.Id, meter.Name, meter.Unit, meter.AssetId })
                .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
            var ids = rows.Whole().ConvertAll(row => row.Id);
            var spans = await context.CountingReadings().Where(row => ids.Contains(row.MeterId) && row.ObservedAt < until)
                .GroupBy(row => new { row.MeterId, row.Epoch })
                .Select(group => new
                {
                    group.Key.MeterId,
                    Before = group.Max(row => row.ObservedAt < start ? row.Value : (decimal?)null),
                    First = group.Min(row => row.ObservedAt >= start ? row.Value : (decimal?)null),
                    Last = group.Max(row => row.ObservedAt >= start ? row.Value : (decimal?)null),
                }).ToListAsync(cancellationToken);
            var used = spans.Where(span => span.Last is not null).GroupBy(span => span.MeterId)
                .ToDictionary(group => group.Key, group => group.Sum(span => span.Last - (span.Before ?? span.First)));
            facts.AddRange(rows.Select(row => new ReportFact(
                row.Id, row.Name, facilityId, null, used.TryGetValue(row.Id, out var use) ? use : null)
            {
                AssetId = row.AssetId,
                Unit = row.Unit,
            }));
        }

        return facts;
    }

    internal async Task<List<ReportFact>> WarrantyAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, end) = (question.From, question.To);
        var rows = await Assets(question).Where(row => row.WarrantyEndsOn >= start && row.WarrantyEndsOn <= end)
            .OrderBy(row => row.Id).Take(ReportLimits.MostRows + 1)
            .Select(row => new { row.Id, row.Code, row.Name, row.FacilityId, row.WarrantyEndsOn })
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, NameOf(row.Code, row.Name), row.FacilityId, row.WarrantyEndsOn,
            row.WarrantyEndsOn!.Value.DayNumber - question.TodayAt(row.FacilityId).DayNumber)
        {
            AssetId = row.Id,
        });
    }

    private async Task<List<PlannedPeriod>> PeriodsAsync(ReportQuestion question, CancellationToken cancellationToken) =>
        await calendar.ReadPeriodsAsync(
            question.Scope, question.UserId,
            new MaintenanceOccurrenceFilter(question.From, question.To, null, question.AssetId, null, null, null),
            cancellationToken);

    private async Task<List<ReportFact>> FiguresAsync(
        ReportQuestion question, Func<AssetReliability, (decimal? Numerator, decimal Denominator)> valueOf,
        CancellationToken cancellationToken)
    {
        var rows = (await Assets(question).OrderBy(row => row.Id).Take(ReportLimits.MostRows + 1)
            .ToListAsync(cancellationToken)).Whole();
        var figures = await reliability.ReadFiguresAsync(
            rows, new WorkPeriod(question.From, question.To), question.UserId, cancellationToken);
        return
        [
            .. rows.Select((row, index) =>
            {
                var (numerator, denominator) = valueOf(figures[index].Figures);
                return new ReportFact(row.Id, NameOf(row.Code, row.Name), row.FacilityId, null, numerator)
                {
                    Denominator = denominator,
                    AssetId = row.Id,
                };
            }),
        ];
    }

    private IQueryable<Asset> Assets(ReportQuestion question)
    {
        var assetId = question.AssetId;
        return assets.Within(question.Scope).Where(row =>
            row.IsActive && row.SampleSetId == null && (assetId == null || row.Id == assetId));
    }

    private static decimal? ObservedHours(AssetReliability figures) =>
        (decimal?)(figures.ObservedTo - figures.ObservedFrom)?.TotalHours;

    private static decimal? RunningHours(AssetReliability figures) =>
        ObservedHours(figures) - (decimal?)figures.StandingHours;

    private static ReportFact FactOf(PlannedPeriod row, decimal value) =>
        new(row.PlanId, row.Title, row.FacilityId, row.DueOn, value)
        {
            AssetId = row.AssetId,
            TeamId = row.TeamId,
            Kind = ReportKind.Of(row.Status),
        };

    private static string NameOf(string code, string name) => string.Create(CultureInfo.InvariantCulture, $"{code} {name}");
}
