using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Reports;

/// <summary>The reports about inspections, findings, controls and vendors.</summary>
public sealed class InspectionReports(
    ProteoDbContext context, InspectionReader inspections, InspectionRoundReader rounds, InspectionForms forms,
    FindingReader findings, ControlPlanReader controls, CertificateReader certificates, VendorFigures vendors)
{
    /// <summary>How many forms are read at once.</summary>
    private const int FormBatch = 200;

    private const int RepeatedFrom = 2;

    /// <summary>
    /// The rounds of the programs. Cleaning and patrols have reports of their own, and a round that somebody added by hand
    /// was not planned.
    /// </summary>
    internal async Task<List<ReportFact>> RoundsAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (sites, teamId, start, end, now) =
            (question.Sites, question.TeamId, question.From, question.To, question.Now);
        var rows = await rounds.Visible(question.Grants, question.UserId)
            .Where(row => sites.Contains(row.FacilityId) && (teamId == null || row.TeamId == teamId)
                && row.PeriodOn >= start && row.PeriodOn <= end && row.DueAt <= now
                && !context.CleaningRounds.Any(other => other.RoundId == row.Id)
                && !context.PatrolRounds.Any(other => other.RoundId == row.Id))
            .OrderBy(row => row.Id).Take(ReportLimits.MostRows + 1)
            .Select(row => new
            {
                row.Id,
                row.ProgramId,
                row.FacilityId,
                row.TeamId,
                row.PeriodOn,
                row.FinishedAt,
                Name = context.InspectionPrograms.Where(program => program.Id == row.ProgramId)
                    .Select(program => program.Name).First(),
            }).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, row.Name, row.FacilityId, row.PeriodOn, row.FinishedAt is null ? 0 : 1)
        {
            TeamId = row.TeamId,
            Kind = new ReportKind($"InspectionProgram.{row.ProgramId}", row.Name),
        });
    }

    internal async Task<List<ReportFact>> ScoresAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var rows = await ReadHandedInAsync(question, cancellationToken);
        var titles = await ReadTitlesAsync(rows, cancellationToken);
        return rows.ConvertAll(row => FactOf(question, row, titles, row.HandedInAt, row.Score));
    }

    /// <summary>How many critical items failed. A form without one is a row with zero.</summary>
    internal async Task<List<ReportFact>> CriticalAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var rows = (await ReadHandedInAsync(question, cancellationToken))
            .FindAll(row => question.Holds(row.FacilityId, row.HandedInAt!.Value));
        var titles = await ReadTitlesAsync(rows, cancellationToken);
        return await FromFormsAsync(
            rows, (row, form) => FactOf(question, row, titles, row.HandedInAt, form.Result.CriticalFieldIds.Length),
            cancellationToken);
    }

    /// <summary>What an open form still needs before it can be handed in.</summary>
    internal async Task<List<ReportFact>> MissingAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var rows = (await Seen(question).Where(row => row.Status == InspectionStatus.Open)
            .OrderBy(row => row.Id).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken)).Whole();
        var titles = await ReadTitlesAsync(rows, cancellationToken);
        return await FromFormsAsync(
            rows,
            (row, form) => FactOf(
                question, row, titles, null, InspectionSummary.Of(form).Unanswered.Count(gap => gap.IsRequired)),
            cancellationToken);
    }

    internal async Task<List<ReportFact>> OpenFindingsAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var owed = FindingRules.Owed.ToArray();
        return (await ReadFindingsAsync(question, rows => rows.Where(row => owed.Contains(row.State)), cancellationToken))
            .ConvertAll(row => FactOf(
                row, null, question.TodayAt(row.FacilityId).DayNumber
                    - question.DayAt(row.FacilityId, row.CreatedAt).DayNumber));
    }

    /// <summary>The findings whose target passed in the days, and which of them somebody had checked by then.</summary>
    internal async Task<List<ReportFact>> CorrectedAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until, now) = (question.Earliest, question.Latest, question.Now);
        var rows = await ReadFindingsAsync(
            question, all => all.Where(row => row.DueAt >= start && row.DueAt < until && row.DueAt <= now), cancellationToken);
        var ids = rows.ConvertAll(row => row.Id);
        var passed = (await context.FindingVerifications
            .Where(row => ids.Contains(row.FindingId) && row.Outcome == VerificationOutcome.Passed)
            .GroupBy(row => row.FindingId).Select(group => new { group.Key, At = group.Min(row => row.DecidedAt) })
            .ToListAsync(cancellationToken)).ToDictionary(row => row.Key, row => row.At);
        return rows.ConvertAll(row => FactOf(
            row, question.DayAt(row.FacilityId, row.DueAt!.Value),
            passed.TryGetValue(row.Id, out var at) && at <= row.DueAt ? 1 : 0));
    }

    /// <summary>The same item of a form at the same asset, more than once in the days.</summary>
    internal async Task<List<ReportFact>> RepeatedAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        var rows = await ReadFindingsAsync(
            question,
            all => all.Where(row => row.CreatedAt >= start && row.CreatedAt < until
                && row.AssetId != null && row.FieldId != null),
            cancellationToken);
        return
        [
            .. rows.Where(row => question.Holds(row.FacilityId, row.CreatedAt))
                .GroupBy(row => new { row.AssetId, row.FieldId, row.FacilityId })
                .Where(group => group.Count() >= RepeatedFrom)
                .Select(group => FactOf(group.MaxBy(row => row.CreatedAt)!, null, group.Count())),
        ];
    }

    internal async Task<List<ReportFact>> CalibrationAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var latest = question.DayOfLatestSite();
        var rows = await (
            from plan in controls.Within(question.Scope, null, question.AssetId)
            join asset in context.Assets on plan.AssetId equals asset.Id
            where plan.IsActive && plan.Type == ControlType.Calibration && plan.NextDueOn < latest
            orderby plan.Id
            select new { plan.Id, plan.Title, plan.AssetId, asset.FacilityId, plan.NextDueOn })
            .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return
        [
            .. rows.Where(row => row.NextDueOn < question.TodayAt(row.FacilityId))
                .Select(row => new ReportFact(row.Id, row.Title, row.FacilityId, null, 1) { AssetId = row.AssetId }),
        ];
    }

    /// <summary>Only the last version of a document counts, because it replaced the others.</summary>
    internal async Task<List<ReportFact>> DocumentsAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, end) = (question.From, question.To);
        var rows = await (
            from certificate in certificates.Within(question.Scope, null, question.AssetId)
            join asset in context.Assets on certificate.AssetId equals asset.Id
            join version in context.CertificateVersions on certificate.Id equals version.CertificateId
            where version.ValidUntil >= start && version.ValidUntil <= end
                && !context.CertificateVersions.Any(later =>
                    later.CertificateId == certificate.Id && later.Number > version.Number)
            orderby certificate.Id
            select new { certificate.Id, certificate.Name, certificate.AssetId, asset.FacilityId, version.ValidUntil })
            .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, row.Name, row.FacilityId, row.ValidUntil,
            row.ValidUntil.DayNumber - question.TodayAt(row.FacilityId).DayNumber)
        {
            AssetId = row.AssetId,
        });
    }

    /// <summary>The same rule as the figures on the page of a vendor.</summary>
    internal async Task<List<ReportFact>> ServiceAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until, now, sites) = (question.Earliest, question.Latest, question.Now, question.Sites);
        var rows = await (
            from job in vendors.JobsFor(question.Grants, question.UserId)
            join vendor in context.Vendors on job.VendorId equals vendor.Id
            where sites.Contains(job.FacilityId)
                && job.Status != VendorJobStatus.Cancelled && job.Status != VendorJobStatus.Declined
                && job.ServiceDueAt >= start && job.ServiceDueAt < until
                && (job.SubmittedAt != null || job.ClosedAt != null || job.ServiceDueAt < now)
            orderby job.Id
            select new
            {
                vendor.Id,
                vendor.Name,
                job.FacilityId,
                job.ServiceDueAt,
                ServedAt = job.SubmittedAt ?? job.ClosedAt,
            }).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, row.Name, row.FacilityId, question.DayAt(row.FacilityId, row.ServiceDueAt!.Value),
            row.ServedAt <= row.ServiceDueAt ? 1 : 0)
        {
            Kind = new ReportKind($"Vendor.{row.Id}", row.Name),
        });
    }

    internal async Task<List<ReportFact>> RatingsAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until, sites) = (question.Earliest, question.Latest, question.Sites);
        var rows = await (
            from job in vendors.JobsFor(question.Grants, question.UserId)
            join rating in context.VendorRatings on job.Id equals rating.JobId
            join vendor in context.Vendors on job.VendorId equals vendor.Id
            where sites.Contains(job.FacilityId) && rating.RatedAt >= start && rating.RatedAt < until
            orderby rating.Id
            select new { vendor.Id, vendor.Name, job.FacilityId, rating.RatedAt, rating.Score })
            .Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new ReportFact(
            row.Id, row.Name, row.FacilityId, question.DayAt(row.FacilityId, row.RatedAt), row.Score)
        {
            Kind = new ReportKind($"Vendor.{row.Id}", row.Name),
        });
    }

    private IQueryable<Inspection> Seen(ReportQuestion question)
    {
        var (sites, assetId) = (question.Sites, question.AssetId);
        return inspections.Visible(question.Grants, question.UserId).AsNoTracking()
            .Where(row => sites.Contains(row.FacilityId) && (assetId == null || row.AssetId == assetId));
    }

    private async Task<List<Inspection>> ReadHandedInAsync(ReportQuestion question, CancellationToken cancellationToken)
    {
        var (start, until) = (question.Earliest, question.Latest);
        return (await Seen(question)
            .Where(row => row.Status == InspectionStatus.HandedIn && row.HandedInAt >= start && row.HandedInAt < until)
            .OrderBy(row => row.Id).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken)).Whole();
    }

    private async Task<Dictionary<Guid, string>> ReadTitlesAsync(
        List<Inspection> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.ProcedureVersionId).Distinct().ToList();
        return (await context.PublishedProcedures.Where(row => ids.Contains(row.Id))
            .Select(row => new { row.Id, row.Title, row.Number }).ToListAsync(cancellationToken))
            .ToDictionary(row => row.Id, row => string.Create(CultureInfo.InvariantCulture, $"{row.Title} ({row.Number})"));
    }

    private async Task<List<ReportFact>> FromFormsAsync(
        List<Inspection> rows, Func<Inspection, InspectionForm, ReportFact> factOf, CancellationToken cancellationToken)
    {
        var facts = new List<ReportFact>(rows.Count);
        foreach (var batch in rows.Chunk(FormBatch))
        {
            var read = await forms.ReadAsync(batch, cancellationToken);
            facts.AddRange(batch.Select(row => factOf(row, read[row.Id])));
        }

        return facts;
    }

    private async Task<List<Finding>> ReadFindingsAsync(
        ReportQuestion question, Func<IQueryable<Finding>, IQueryable<Finding>> filter, CancellationToken cancellationToken)
    {
        var (sites, assetId) = (question.Sites, question.AssetId);
        var rows = findings.Visible(question.Grants, question.UserId).AsNoTracking()
            .Where(row => sites.Contains(row.FacilityId) && (assetId == null || row.AssetId == assetId));
        return (await filter(rows).OrderBy(row => row.Id).Take(ReportLimits.MostRows + 1).ToListAsync(cancellationToken))
            .Whole();
    }

    private static ReportFact FactOf(Finding row, DateOnly? on, decimal value) =>
        new(row.Id, row.Title, row.FacilityId, on, value) { AssetId = row.AssetId, Kind = ReportKind.Of(row.Severity) };

    private static ReportFact FactOf(
        ReportQuestion question, Inspection row, Dictionary<Guid, string> titles, DateTimeOffset? at, decimal? value)
    {
        var title = titles[row.ProcedureVersionId];
        return new ReportFact(
            row.Id, title, row.FacilityId, at is { } time ? question.DayAt(row.FacilityId, time) : null, value)
        {
            AssetId = row.AssetId,
            Kind = new ReportKind($"Procedure.{row.ProcedureVersionId}", title),
        };
    }
}
