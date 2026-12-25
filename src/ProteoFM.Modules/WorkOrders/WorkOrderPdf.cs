using System.Globalization;
using SkiaSharp;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What stands on the page. Notes for the organization alone are not here, because a file can travel on.</summary>
/// <param name="TimeZone">The time zone of the facility, in which every time is shown.</param>
/// <param name="WorkTypeKey">Set for a kind of the system, which has no name.</param>
/// <param name="Responsible">The assigned person, otherwise the team or the department that holds the work.</param>
public sealed record WorkOrderSheet(
    string Organization, string Number, string Title, WorkOrderStatus Status, WorkPriority Priority,
    string? WorkTypeKey, string? WorkTypeName, string? Category, IReadOnlyList<string> Place, string? Asset,
    string? Responsible, DateTimeOffset? DueAt, int? EstimateMinutes, string? EnteredBy, DateTimeOffset EnteredAt,
    DateTimeOffset? SubmittedAt, DateTimeOffset? ClosedAt, string? ClosureCode, string Description, string? Solution,
    string? CancelReason, string TimeZone);

/// <summary>Draws a work order as a PDF.</summary>
public static class WorkOrderPdf
{
    public const string ContentType = "application/pdf";
    private const string PlaceSeparator = " / ";
    private const float SmallSize = 10;
    private const float TextSize = 11;
    private const float HeadingSize = 13;
    private const float TitleSize = 18;
    private const float Gap = 14;

    // A heading and two lines below it.
    private const float SectionStart = 60;

    public static byte[] Draw(WorkOrderSheet sheet, string locale, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var texts = WorkOrderPdfTexts.In(locale);
        var culture = CultureInfo.GetCultureInfo(locale);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(sheet.TimeZone);
        using var pages = new PdfPages();
        pages.AddText($"{sheet.Organization} · {texts.Title} {sheet.Number}", SmallSize, isPale: true);
        pages.AddText(sheet.Title, TitleSize, isBold: true);
        pages.AddSpace(Gap);

        var fields = texts.Fields;
        AddField(fields.Status, texts.Statuses[sheet.Status]);
        AddField(fields.Priority, texts.Priorities[sheet.Priority]);
        AddField(fields.WorkType, sheet.WorkTypeKey is { } key ? texts.WorkTypes[key] : sheet.WorkTypeName);
        AddField(fields.Category, sheet.Category);
        AddField(fields.Place, string.Join(PlaceSeparator, sheet.Place));
        AddField(fields.Asset, sheet.Asset);
        AddField(fields.Responsible, sheet.Responsible);
        AddField(fields.Due, Time(sheet.DueAt));
        AddField(
            fields.Estimate,
            sheet.EstimateMinutes is { } minutes
                ? texts.Minutes.Replace("{count}", minutes.ToString(culture), StringComparison.Ordinal)
                : null);
        AddField(fields.EnteredBy, sheet.EnteredBy);
        AddField(fields.EnteredAt, Time(sheet.EnteredAt));
        AddField(fields.SubmittedAt, Time(sheet.SubmittedAt));
        AddField(fields.ClosedAt, Time(sheet.ClosedAt));
        AddField(fields.ClosureCode, sheet.ClosureCode);

        AddSection(texts.Description, sheet.Description);
        AddSection(texts.Solution, sheet.Solution);
        AddSection(texts.CancelReason, sheet.CancelReason);

        var printed = texts.Printed.Replace("{time}", Time(now), StringComparison.Ordinal);
        var metadata = SKDocumentPdfMetadata.Default with
        {
            Title = $"{sheet.Number} {sheet.Title}",
            Author = sheet.Organization,
            Creation = now.UtcDateTime,
        };
        return pages.Write(metadata, (page, count) => string.Join(
            " · ", sheet.Number, printed,
            texts.Page.Replace("{page}", page.ToString(culture), StringComparison.Ordinal)
                .Replace("{pages}", count.ToString(culture), StringComparison.Ordinal)));

        void AddField(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                pages.AddField(label, value, TextSize);
            }
        }

        void AddSection(string heading, string? text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                pages.AddSpace(Gap);
                pages.Keep(SectionStart);
                pages.AddText(heading, HeadingSize, isBold: true);
                pages.AddText(text, TextSize);
            }
        }

        string? Time(DateTimeOffset? time) => time is { } known
            ? $"{TimeZoneInfo.ConvertTime(known, zone).ToString("d MMMM yyyy HH:mm", culture)} ({sheet.TimeZone})"
            : null;
    }
}
