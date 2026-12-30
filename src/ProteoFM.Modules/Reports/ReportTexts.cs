using System.Text.Json;

namespace ProteoFM.Modules.Reports;

public sealed record ReportText(string Name, string Description);

/// <summary>The words of the reports in one language, for the screen, the files and the mails.</summary>
/// <param name="Kinds">The names of the fixed kinds, as in "HoldReason.parts". What somebody wrote has no entry.</param>
/// <param name="Partial">Said beside every amount from which labour is left out.</param>
/// <param name="MailSubject">With the name of the report as {0}.</param>
/// <param name="MailText">With the first day as {0}, the last one as {1} and the end of the link as {2}.</param>
public sealed record ReportTexts(
    string Name, string Site, string Day, string Kind, string Value, string Unit, string Numerator, string Denominator,
    string Total, string NoData, string Rows, string Partial, string Filters, string All, string From, string To,
    string Team, string Asset, string Yes, string Page, string MailSubject, string MailText,
    IReadOnlyDictionary<ReportGroup, string> Groups, IReadOnlyDictionary<ReportUnit, string> Units,
    IReadOnlyDictionary<string, string> Kinds, IReadOnlyDictionary<string, ReportText> Reports)
{
    private const string ResourceName = "ProteoFM.Modules.Reports.report-texts.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, ReportTexts> Languages { get; } = Load();

    /// <summary>The name of a kind. A fixed kind can stand before what somebody wrote, as in "Level 2".</summary>
    internal string NameOf(ReportKind kind, ExportTexts words) => (NameOf(kind.Key, words), kind.Name) switch
    {
        ({ } known, { } own) => $"{known} {own}",
        (null, { } own) => own,
        ({ } known, null) => known,
        _ => kind.Key,
    };

    private string? NameOf(string key, ExportTexts words)
    {
        var parts = key.Split('.', 2);
        var entry = parts.Length < 2 ? key : $"{parts[0]}.{JsonNamingPolicy.CamelCase.ConvertName(parts[1])}";
        if (Kinds.TryGetValue(entry, out var own))
        {
            return own;
        }

        if (parts.Length < 2)
        {
            return null;
        }

        return parts[0] switch
        {
            nameof(WorkOrders.WorkOrderStatus) => words.Statuses[Enum.Parse<WorkOrders.WorkOrderStatus>(parts[1])],
            nameof(WorkOrders.WorkPriority) => words.Priorities[Enum.Parse<WorkOrders.WorkPriority>(parts[1])],
            nameof(Parts.StockMovementKind) => words.Stock.Kinds[Enum.Parse<Parts.StockMovementKind>(parts[1])],
            nameof(Costs.CostKind) => words.Costs.Kinds[Enum.Parse<Costs.CostKind>(parts[1])],
            "WorkType" => words.WorkTypes.GetValueOrDefault(parts[1]),
            _ => null,
        };
    }

    private static Dictionary<string, ReportTexts> Load()
    {
        using var stream = typeof(ReportTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, ReportTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
