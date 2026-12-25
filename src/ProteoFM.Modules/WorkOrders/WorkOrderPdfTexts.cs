using System.Text.Json;
using ProteoFM.Modules.Mail;

namespace ProteoFM.Modules.WorkOrders;

public sealed record WorkOrderPdfFields(
    string Status, string Priority, string WorkType, string Category, string Place, string Asset, string Responsible,
    string Due, string Estimate, string EnteredBy, string EnteredAt, string SubmittedAt, string ClosedAt,
    string ClosureCode);

/// <summary>The words of the PDF and of its message in one language. Shared words are those of the interface.</summary>
public sealed record WorkOrderPdfTexts(
    string Title, WorkOrderPdfFields Fields, string Description, string Solution, string CancelReason, string Minutes,
    string TimeFormat, string Printed, string Page, IReadOnlyDictionary<WorkOrderStatus, string> Statuses,
    IReadOnlyDictionary<WorkPriority, string> Priorities, IReadOnlyDictionary<string, string> WorkTypes, MailText Mail)
{
    private const string FallbackLocale = "en";
    private const string ResourceName = "ProteoFM.Modules.WorkOrders.work-order-pdf.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, WorkOrderPdfTexts> All { get; } = Load();

    /// <summary>The texts in a language, or in English when there are none.</summary>
    public static WorkOrderPdfTexts In(string locale) => All.GetValueOrDefault(locale) ?? All[FallbackLocale];

    /// <summary>The message that carries the PDF. The title comes last, because people write it.</summary>
    public MailText Fill(WorkOrderSheet sheet, string sender)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new MailText(Put(Mail.Subject), Put(Mail.Body));

        string Put(string text) => text.Replace("{number}", sheet.Number, StringComparison.Ordinal)
            .Replace("{organization}", sheet.Organization, StringComparison.Ordinal)
            .Replace("{sender}", sender, StringComparison.Ordinal)
            .Replace("{title}", sheet.Title, StringComparison.Ordinal);
    }

    private static Dictionary<string, WorkOrderPdfTexts> Load()
    {
        using var stream = typeof(WorkOrderPdfTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, WorkOrderPdfTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
