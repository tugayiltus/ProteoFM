using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>
/// Writes the evidence of one site and one time into a file. Nothing of it is kept, so every request asks for the rights and
/// reads the records again.
/// </summary>
public sealed class EnvironmentEvidence(
    ProteoDbContext context, OrganizationAccess access, EnvironmentReader reader, TimeProvider clock)
{
    private const string DayFormat = "yyyy-MM-dd";

    /// <summary>A period belongs to the time in which its last day lies, so it stands in exactly one of two packages.</summary>
    public Task<ExportedFile> ExportAsync(
        ActiveSession active, Guid facilityId, DateOnly from, DateOnly to, string? language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        if (to < from)
        {
            throw FieldChecks.NotSupported("to");
        }

        var texts = EvidenceTexts.Languages[active.LanguageFor(language)];
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var site = scope.Includes(facilityId)
                ? await context.LocationNodes.Where(row => row.Id == facilityId)
                    .Join(context.Facilities, row => row.Id, row => row.Id, (row, _) => row.Name)
                    .SingleOrDefaultAsync(token)
                : null;
            if (site is null)
            {
                throw EnvironmentRefusals.NotFound();
            }

            var zone = await context.FindZoneAsync(facilityId, token);
            var book = await ReadAsync(facilityId, from, to, token);
            var now = clock.GetUtcNow();
            IReadOnlyList<XlsxSheet> sheets =
            [
                WriteCover(book, texts, site, from, to, LocalTime(now, zone)),
                WriteObligations(book, texts),
                WritePeriods(book, texts, zone),
                WriteThresholds(book, texts, zone),
                WriteBreaches(book, texts, zone),
                WriteDocuments(book, texts),
            ];
            return new ExportedFile(
                XlsxFile.Write(sheets), ReportExportService.XlsxType, $"environment-{Write(from)}-{Write(to)}.xlsx");
        }, cancellationToken);
    }

    private async Task<Book> ReadAsync(
        Guid facilityId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var all = await context.EnvironmentObligations.AsNoTracking().Where(row => row.FacilityId == facilityId)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(cancellationToken);
        var items = (await reader.DescribeAsync(all, cancellationToken)).ToDictionary(row => row.Id);
        var periods = (await reader.ReadPeriodsAsync(all, cancellationToken)).ToDictionary(
            entry => entry.Key,
            entry => entry.Value.Where(period => period.LastDay >= from && period.LastDay <= to).ToList());
        if (periods.Values.Sum(rows => rows.Count) > ReportExportService.LargestExport)
        {
            throw new RejectedException(RejectionKind.Mismatch, "report.export_too_large");
        }

        var ids = all.ConvertAll(row => row.Id);
        var documents = await context.EnvironmentDocuments.AsNoTracking()
            .Where(row => ids.Contains(row.ObligationId) && (row.ValidUntil == null || row.ValidUntil >= from))
            .OrderBy(row => row.Id)
            .Select(row => new DocumentRow(
                row, context.Files.Where(file => file.Id == row.FileId).Select(file => file.Name).SingleOrDefault()))
            .ToListAsync(cancellationToken);
        var zone = await context.FindZoneAsync(facilityId, cancellationToken);
        documents.RemoveAll(row => zone.DayOf(row.Document.CreatedAt) > to);
        var rows = all.FindAll(row => periods[row.Id].Count > 0
            || (row.StartsOn <= to && (row.EndsOn is null || row.EndsOn >= from))
            || documents.Exists(paper => paper.Document.ObligationId == row.Id));
        var thresholds = await ReadThresholdsAsync(ids, periods, zone, to, cancellationToken);
        return new Book(
            rows.ConvertAll(row => items[row.Id]), periods, thresholds,
            await ReadBreachesAsync(ids, from, to, cancellationToken), documents);
    }

    /// <summary>The limits that judged a value of the package, and all others that were approved until its last day.</summary>
    private async Task<List<ThresholdRow>> ReadThresholdsAsync(
        List<Guid> ids, Dictionary<Guid, List<EnvironmentPeriodItem>> periods, TimeZoneInfo zone, DateOnly to,
        CancellationToken cancellationToken)
    {
        var rows = await context.EnvironmentThresholds.AsNoTracking()
            .Where(row => ids.Contains(row.ObligationId) && row.State == EnvironmentThresholdState.Approved)
            .OrderBy(row => row.ObligationId).ThenBy(row => row.Number)
            .Select(row => new ThresholdRow(
                row,
                context.MemberProfiles.Where(person => person.UserId == row.WrittenBy)
                    .Select(person => person.DisplayName).SingleOrDefault(),
                context.MemberProfiles.Where(person => person.UserId == row.DecidedBy)
                    .Select(person => person.DisplayName).SingleOrDefault()))
            .ToListAsync(cancellationToken);
        return rows.FindAll(row => zone.DayOf(row.Threshold.DecidedAt!.Value) <= to
            || periods[row.Threshold.ObligationId].Exists(period => period.ThresholdNumber == row.Threshold.Number));
    }

    /// <summary>A breach belongs to the time of its period, or of the last day of its document.</summary>
    private Task<List<BreachRow>> ReadBreachesAsync(
        List<Guid> ids, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        context.EnvironmentBreaches.Where(row => ids.Contains(row.ObligationId)
                && (context.EnvironmentPeriods.Any(
                        period => period.Id == row.PeriodId && period.LastDay >= from && period.LastDay <= to)
                    || context.EnvironmentDocuments.Any(
                        paper => paper.Id == row.DocumentId && paper.ValidUntil >= from && paper.ValidUntil <= to)))
            .OrderBy(row => row.Id)
            .Select(row => new BreachRow(
                row.ObligationId, row.Kind,
                context.EnvironmentPeriods.Where(period => period.Id == row.PeriodId)
                    .Select(period => (DateOnly?)period.FirstDay).SingleOrDefault(),
                context.EnvironmentDocuments.Where(paper => paper.Id == row.DocumentId).Select(paper => paper.Name)
                    .SingleOrDefault(),
                row.CreatedAt,
                context.Findings.Where(finding => finding.Id == row.FindingId).Select(finding => finding.State)
                    .Single()))
            .ToListAsync(cancellationToken);

    private static XlsxSheet WriteCover(
        Book book, EvidenceTexts texts, string site, DateOnly from, DateOnly to, DateTime createdAt)
    {
        var counts = EnvironmentReader.Count([.. book.Periods.Values.SelectMany(rows => rows)]);
        return new XlsxSheet(
            texts.Sheets[EvidenceSheet.Cover], texts.Columns[EvidenceSheet.Cover],
            [
                [texts.Site, site],
                [texts.From, Write(from)],
                [texts.To, Write(to)],
                [texts.CreatedAt, createdAt],
                [texts.Sheets[EvidenceSheet.Obligations], book.Obligations.Count],
                [texts.Sheets[EvidenceSheet.Periods], counts.Total],
                [texts.States[EnvironmentPeriodState.Within], counts.Within],
                [texts.States[EnvironmentPeriodState.Outside], counts.Outside],
                [texts.States[EnvironmentPeriodState.Unjudged], counts.Unjudged],
                [texts.States[EnvironmentPeriodState.Missing], counts.Missing],
                [texts.States[EnvironmentPeriodState.Waiting], counts.Waiting],
                [texts.Sheets[EvidenceSheet.Breaches], book.Breaches.Count],
                [texts.Note, texts.MissingNote],
            ]);
    }

    private static XlsxSheet WriteObligations(Book book, EvidenceTexts texts) => new(
        texts.Sheets[EvidenceSheet.Obligations], texts.Columns[EvidenceSheet.Obligations],
        book.Obligations.ConvertAll(IReadOnlyList<object?> (row) =>
        [
            row.Name, texts.Media[row.Medium], row.Source, row.Responsible?.Name ?? row.Team?.Name,
            row.ProcedureTitle, row.FieldLabel, row.Unit, Write(row.StartsOn), Write(row.EndsOn),
        ]));

    private static XlsxSheet WritePeriods(Book book, EvidenceTexts texts, TimeZoneInfo zone) => new(
        texts.Sheets[EvidenceSheet.Periods], texts.Columns[EvidenceSheet.Periods],
        [
            .. from obligation in book.Obligations
               from period in book.Periods[obligation.Id]
               select (IReadOnlyList<object?>)
               [
                   obligation.Name, Write(period.FirstDay), Write(period.LastDay), LocalTime(period.DueAt, zone),
                   texts.States[period.State], period.IsLate ? texts.Yes : texts.No, Write(period.Value), period.Unit,
                   period.ThresholdNumber,
                   period.RecordedAt is { } time ? LocalTime(time, zone) : null, period.RecordedBy,
               ],
        ]);

    private static XlsxSheet WriteThresholds(Book book, EvidenceTexts texts, TimeZoneInfo zone) => new(
        texts.Sheets[EvidenceSheet.Thresholds], texts.Columns[EvidenceSheet.Thresholds],
        [
            .. from obligation in book.Obligations
               from row in book.Thresholds
               let limit = row.Threshold
               where limit.ObligationId == obligation.Id
               select (IReadOnlyList<object?>)
               [
                   obligation.Name, limit.Number, Write(limit.Least), Write(limit.Most), obligation.Unit, limit.Basis,
                   row.WrittenBy, row.ApprovedBy, LocalTime(limit.DecidedAt!.Value, zone),
               ],
        ]);

    private static XlsxSheet WriteBreaches(Book book, EvidenceTexts texts, TimeZoneInfo zone) => new(
        texts.Sheets[EvidenceSheet.Breaches], texts.Columns[EvidenceSheet.Breaches],
        [
            .. from obligation in book.Obligations
               from breach in book.Breaches
               where breach.ObligationId == obligation.Id
               select (IReadOnlyList<object?>)
               [
                   obligation.Name, texts.Kinds[breach.Kind], Write(breach.PeriodFirstDay), breach.Document,
                   LocalTime(breach.CreatedAt, zone), texts.Cases[breach.State],
               ],
        ]);

    private static XlsxSheet WriteDocuments(Book book, EvidenceTexts texts) => new(
        texts.Sheets[EvidenceSheet.Documents], texts.Columns[EvidenceSheet.Documents],
        [
            .. from obligation in book.Obligations
               from row in book.Documents
               where row.Document.ObligationId == obligation.Id
               select (IReadOnlyList<object?>)
               [
                   obligation.Name, row.Document.Name, row.Document.DocumentNumber, Write(row.Document.ValidUntil),
                   row.FileName,
               ],
        ]);

    private static DateTime LocalTime(DateTimeOffset time, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(time, zone).DateTime;

    private static string? Write(DateOnly? day) => day?.ToString(DayFormat, CultureInfo.InvariantCulture);

    /// <summary>As text, so that no digit gets lost.</summary>
    private static string? Write(decimal? value) => value?.ToString(CultureInfo.InvariantCulture);

    private sealed record Book(
        List<EnvironmentObligationItem> Obligations, Dictionary<Guid, List<EnvironmentPeriodItem>> Periods,
        List<ThresholdRow> Thresholds, List<BreachRow> Breaches, List<DocumentRow> Documents);

    private sealed record ThresholdRow(EnvironmentThreshold Threshold, string? WrittenBy, string? ApprovedBy);

    private sealed record DocumentRow(EnvironmentDocument Document, string? FileName);

    private sealed record BreachRow(
        Guid ObligationId, EnvironmentBreachKind Kind, DateOnly? PeriodFirstDay, string? Document, DateTimeOffset CreatedAt,
        FindingState State);
}
