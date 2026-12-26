using System.Globalization;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.WorkOrders;
using SkiaSharp;

namespace ProteoFM.Modules.Compliance;

/// <summary>Draws a record. It shows no time of its own making, so a repeated drawing says the same.</summary>
public static class CompliancePdf
{
    public const string ContentType = "application/pdf";
    private const string Separator = " · ";
    private const float SmallSize = 10;
    private const float TextSize = 11;
    private const float HeadingSize = 13;
    private const float TitleSize = 18;
    private const float Gap = 14;

    // A heading and two lines below it.
    private const float SectionStart = 60;

    public static byte[] Draw(ComplianceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var texts = CompliancePdfTexts.In(snapshot.Locale);
        var culture = CultureInfo.GetCultureInfo(snapshot.Locale);
        var isWork = snapshot.Source == ComplianceSource.WorkOrder;
        var title = isWork ? texts.WorkOrder : texts.Inspection;
        using var pages = new PdfPages();
        pages.AddText($"{snapshot.Organization}{Separator}{texts.Title}", SmallSize, isPale: true);
        pages.AddText(title, TitleSize, isBold: true);
        pages.AddText(texts.Notice, SmallSize);
        pages.AddSpace(Gap);
        AddHeading();
        AddFindings();
        if (snapshot.Work is { } work)
        {
            pages.AddSpace(Gap);
            pages.Keep(SectionStart);
            WorkOrderPdf.AddContent(pages, work, snapshot.Locale);
        }

        AddFiles();
        foreach (var form in snapshot.Forms)
        {
            pages.AddSpace(Gap);
            pages.Keep(SectionStart);
            InspectionPdf.AddContent(pages, form.ToSheet(), snapshot.Locale);
        }

        var metadata = SKDocumentPdfMetadata.Default with
        {
            Title = $"{texts.Title}{Separator}{title}",
            Author = snapshot.Organization,
            Creation = snapshot.ApprovedAt.UtcDateTime,
        };
        return pages.Write(metadata, (page, count) => string.Join(
            Separator, texts.Notice,
            texts.Page.Replace("{page}", page.ToString(culture), StringComparison.Ordinal)
                .Replace("{pages}", count.ToString(culture), StringComparison.Ordinal)));

        void AddHeading()
        {
            var labels = texts.Fields;
            AddField(isWork ? labels.Work : labels.Inspection, snapshot.SourceId.ToString());
            AddField(labels.Number, snapshot.Number.ToString(culture));
            AddField(labels.Replaces, snapshot.PreviousId?.ToString());
            AddField(isWork ? labels.ClosedAt : labels.HandedInAt, Time(snapshot.ApprovedAt));
            AddField(isWork ? labels.ClosedBy : labels.HandedInBy, NameOf(snapshot.ApprovedByName));
        }

        void AddFindings()
        {
            AddTitle(texts.Findings);
            if (snapshot.Findings.Count == 0)
            {
                pages.AddText(texts.NoFindings, TextSize);
                return;
            }

            var open = snapshot.Findings.Count(finding => finding.Item.State != FindingState.Closed);
            if (open > 0)
            {
                pages.AddText(
                    texts.OpenFindings.Replace("{count}", open.ToString(culture), StringComparison.Ordinal), TextSize,
                    isBold: true);
            }

            foreach (var finding in snapshot.Findings)
            {
                AddFinding(finding);
            }
        }

        void AddFinding(FindingDetails finding)
        {
            var labels = texts.Finding;
            var item = finding.Item;
            pages.AddSpace(Gap);
            pages.Keep(SectionStart);
            pages.AddText(item.Title, TextSize, isBold: true);
            AddField(labels.State, texts.States[item.State]);
            AddField(labels.Severity, texts.Severities[item.Severity]);
            AddField(labels.Description, finding.Description);
            AddField(labels.Responsible, item.ResponsibleId is null ? null : NameOf(item.ResponsibleName));
            AddField(labels.Due, item.DueAt is { } due ? Time(due) : null);
            // Without its title, because whoever opens the record may not be allowed to open that work.
            AddField(labels.CorrectiveWork, item.CorrectiveWork?.Number);
            foreach (var correction in finding.Corrections.OrderBy(row => row.CorrectedAt))
            {
                AddField(labels.RootCause, correction.RootCause);
                AddField(labels.Correction, $"{correction.Correction}\n{Signed(correction.CorrectedByName, correction.CorrectedAt)}");
                AddField(labels.Prevention, correction.Prevention);
                foreach (var verdict in finding.Verifications.Where(row => row.CorrectionId == correction.Id)
                    .OrderBy(row => row.DecidedAt))
                {
                    AddField(
                        labels.Verification,
                        $"{texts.Outcomes[verdict.Outcome]}{Separator}{verdict.Reason}\n{Signed(verdict.DecidedByName, verdict.DecidedAt)}");
                }
            }
        }

        void AddFiles()
        {
            if (snapshot.Files.Count == 0)
            {
                return;
            }

            AddTitle(texts.Files);
            foreach (var file in snapshot.Files)
            {
                pages.AddText($"{file.Name}{Separator}{Time(file.AddedAt)}{Separator}{file.Id}", TextSize);
            }
        }

        void AddTitle(string heading)
        {
            pages.AddSpace(Gap);
            pages.Keep(SectionStart);
            pages.AddText(heading, HeadingSize, isBold: true);
        }

        void AddField(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                pages.AddField(label, value, TextSize);
            }
        }

        string NameOf(string? name) => name ?? texts.Unknown;

        string Signed(string? name, DateTimeOffset time) => texts.SignedBy
            .Replace("{time}", Time(time), StringComparison.Ordinal)
            .Replace("{name}", NameOf(name), StringComparison.Ordinal);

        string Time(DateTimeOffset time) =>
            $"{TimeZoneInfo.ConvertTimeBySystemTimeZoneId(time, snapshot.TimeZone).ToString(texts.TimeFormat, culture)} ({snapshot.TimeZone})";
    }
}
