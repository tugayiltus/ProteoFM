using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using SkiaSharp;

namespace ProteoFM.Modules.Reports;

public enum ReportFormat
{
    Csv,
    Xlsx,
    Pdf,
}

/// <summary>
/// Writes a report into a file. It asks <see cref="ReportService"/> the same question as the screen, so a file holds exactly
/// the rows and the totals that its reader sees there.
/// </summary>
public sealed class ReportFileService(ProteoDbContext context, OrganizationAccess access, ReportService reports)
{
    private const string DayFormat = "yyyy-MM-dd";
    private const string NumberFormat = "#,0.####";
    private const string Separator = " · ";
    private const float SmallSize = 9;
    private const float TextSize = 10;
    private const float TotalSize = 12;
    private const float TitleSize = 18;
    private const float Gap = 12;

    public Task<ExportedFile> ExportAsync(
        ActiveSession active, string reportId, ReportFilter filter, ReportFormat format, string? language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        return access.ExecuteForMemberAsync(
            active, (grants, token) => WriteAsync(active, grants, reportId, filter, format, language, token), cancellationToken);
    }

    /// <summary>Runs inside the work of somebody else, with the grants that were read there.</summary>
    internal async Task<ExportedFile> WriteAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, string reportId, ReportFilter filter,
        ReportFormat format, string? language, CancellationToken cancellationToken)
    {
        var answer = await reports.AskAsync(active, grants, reportId, filter, language, cancellationToken);
        var team = await context.Teams.Where(row => row.Id == filter.TeamId).Select(row => row.Name)
            .SingleOrDefaultAsync(cancellationToken);
        // Only a name that already stands in the rows. The filter alone does not tell what an asset is called.
        var asset = answer.Facts.Select(answer.AssetOf).FirstOrDefault(name => name is not null);
        var described = Describe(answer, team, asset);
        var name = $"{answer.Report.Id}-{Day(DateOnly.FromDateTime(answer.Question.Now.UtcDateTime))}";
        switch (format)
        {
            case ReportFormat.Csv:
                var sheet = SheetOf(answer);
                return new ExportedFile(CsvFile.Write(sheet.Headers, sheet.Rows), ReportExportService.CsvType, $"{name}.csv");
            case ReportFormat.Xlsx:
                return new ExportedFile(
                    XlsxFile.Write([SheetOf(answer), new XlsxSheet(
                        answer.Words.FilterSheet, [answer.Words.Filter, answer.Words.Value],
                        [
                            .. described.Select(line => (IReadOnlyList<object?>)[line.Label, line.Value]),
                            .. answer.Totals.Select(figure => (IReadOnlyList<object?>)
                                [TotalLabel(answer, figure), figure.Value ?? (object)answer.Texts.NoData]),
                        ])]),
                    ReportExportService.XlsxType, $"{name}.xlsx");
            case ReportFormat.Pdf:
                var organization = await context.Tenants.Where(row => row.Id == active.TenantId).Select(row => row.Name)
                    .SingleAsync(cancellationToken);
                return new ExportedFile(
                    Draw(answer, described, organization, CultureInfo.GetCultureInfo(active.LanguageFor(language))),
                    WorkOrderPdf.ContentType, $"{name}.pdf");
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }

    private static XlsxSheet SheetOf(ReportAnswer answer)
    {
        var texts = answer.Texts;
        return new XlsxSheet(
            answer.Report.Id,
            [
                texts.Name, texts.Site, texts.Day, texts.Team, texts.Asset, texts.Kind, texts.Value, texts.Unit,
                texts.Numerator, texts.Denominator, texts.Partial,
            ],
            answer.Facts.ConvertAll(fact =>
            {
                var row = answer.RowOf(fact);
                return (IReadOnlyList<object?>)
                [
                    row.Name, row.FacilityName, row.On is { } on ? Day(on) : null, row.TeamName, row.AssetName, row.Kind,
                    row.Value, UnitOf(answer, row.Unit), row.Numerator, row.Denominator, row.IsPartial ? texts.Yes : null,
                ];
            }));
    }

    private static List<(string Label, string Value)> Describe(ReportAnswer answer, string? team, string? asset)
    {
        var (texts, filter) = (answer.Texts, answer.Filter);
        var hasDays = answer.Report.Time is not ReportTime.Now;
        return
        [
            (answer.Words.Filters[ExportFilter.CreatedAt],
                answer.Question.Now.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
            (texts.From, hasDays ? Day(answer.Question.From) : texts.All),
            (texts.To, hasDays ? Day(answer.Question.To) : texts.All),
            (texts.Site, filter.FacilityId is { } site ? answer.Sites[site] : texts.All),
            (texts.Team, filter.TeamId is { } teamId ? team ?? teamId.ToString() : texts.All),
            (texts.Asset, filter.AssetId is { } assetId ? asset ?? assetId.ToString() : texts.All),
            (texts.Rows, answer.Facts.Count.ToString(CultureInfo.InvariantCulture)),
        ];
    }

    private static byte[] Draw(
        ReportAnswer answer, List<(string Label, string Value)> described, string organization, CultureInfo culture)
    {
        var texts = answer.Texts;
        var title = texts.Reports[answer.Report.Id];
        using var pages = new PdfPages();
        pages.AddText(organization, SmallSize, isPale: true);
        pages.AddText(title.Name, TitleSize, isBold: true);
        pages.AddText(title.Description, TextSize, isPale: true);
        pages.AddSpace(Gap);
        foreach (var (label, value) in described)
        {
            pages.AddField(label, value, TextSize);
        }

        pages.AddSpace(Gap);
        if (answer.Totals.Count == 0)
        {
            pages.AddText(texts.NoData, TotalSize, isBold: true);
        }

        foreach (var figure in answer.Totals)
        {
            pages.AddText(
                $"{TotalLabel(answer, figure)}: {Number(figure.Value) ?? texts.NoData}", TotalSize, isBold: true);
            if (answer.Report.Fold is ReportFold.Share or ReportFold.Mean)
            {
                pages.AddText(
                    $"{texts.Numerator} {Number(figure.Numerator)}{Separator}{texts.Denominator} {Number(figure.Denominator)}",
                    SmallSize, isPale: true);
            }
        }

        pages.AddSpace(Gap);
        foreach (var row in answer.Facts.Select(answer.RowOf))
        {
            var amount = Number(row.Value) is { } value ? $"{value} {UnitOf(answer, row.Unit)}" : texts.NoData;
            pages.AddField(
                string.Join(Separator, new[] { row.On is { } on ? Day(on) : null, amount }.OfType<string>()),
                string.Join(Separator, new[] { row.Name, row.FacilityName, row.TeamName, row.AssetName, row.Kind }
                    .Where(part => !string.IsNullOrEmpty(part))),
                SmallSize);
        }

        var metadata = SKDocumentPdfMetadata.Default with
        {
            Title = title.Name,
            Author = organization,
            Creation = answer.Question.Now.UtcDateTime,
        };
        return pages.Write(metadata, (page, count) => string.Join(
            Separator, title.Name, string.Create(culture, $"{texts.Page} {page} / {count}")));

        string? Number(decimal? value) => value?.ToString(NumberFormat, culture);
    }

    private static string TotalLabel(ReportAnswer answer, ReportFigure figure)
    {
        var label = $"{answer.Texts.Total} ({UnitOf(answer, figure.Unit)})";
        return answer.IsPartial ? $"{label}, {answer.Texts.Partial}" : label;
    }

    private static string UnitOf(ReportAnswer answer, string? unit) => unit ?? answer.Texts.Units[answer.Report.Unit];

    private static string Day(DateOnly day) => day.ToString(DayFormat, CultureInfo.InvariantCulture);
}
