using System.Net;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>One operation view as a person reads it, with its cells by the name of their column.</summary>
public sealed class OperationSheet(JsonElement view)
{
    public JsonElement View { get; } = view;

    public IReadOnlyList<OperationSheetRow> Rows { get; } =
    [
        .. view.GetProperty("rows").GetProperty("items").EnumerateArray()
            .Select(row => new OperationSheetRow(row.GetProperty("key").GetString(), CellsOf(view, row.GetProperty("cells")))),
    ];

    public OperationSheetRow Totals { get; } = new(null, CellsOf(view, view.GetProperty("totals")));

    public bool HidesPersons => View.GetProperty("hidesPersons").GetBoolean();

    /// <summary>The columns whose counts open a list of works.</summary>
    public IReadOnlyList<string> Counts { get; } =
    [
        .. view.GetProperty("columns").EnumerateArray().Where(column => column.GetProperty("opensWorks").GetBoolean())
            .Select(column => column.GetProperty("id").GetString()!),
    ];

    private static Dictionary<string, JsonElement> CellsOf(JsonElement view, JsonElement cells) =>
        view.GetProperty("columns").EnumerateArray().Zip(cells.EnumerateArray())
            .ToDictionary(pair => pair.First.GetProperty("id").GetString()!, pair => pair.Second);
}

public sealed record OperationSheetRow(string? Key, IReadOnlyDictionary<string, JsonElement> Cells)
{
    public decimal? Value(string column) =>
        Cells[column].GetProperty("value") is { ValueKind: JsonValueKind.Number } value ? value.GetDecimal() : null;

    public string? Text(string column) => Cells[column].GetProperty("text").GetString();

    public string? Gap(string column) => Cells[column].GetProperty("gap").GetString();

    public string? Term(string column) => Cells[column].GetProperty("term").GetString();

    public DateTimeOffset At(string column) => Cells[column].GetProperty("at").GetDateTimeOffset();
}

public static class OperationViews
{
    private const string Path = "reports/operations";

    private static readonly string[] Interventions = ["V01", "V02", "V03", "V04", "V05", "V06", "V07", "V08", "A13", "A21"];

    /// <summary>The names of the views, in the order of the server.</summary>
    public static IReadOnlyList<string> Ids { get; } =
        [.. Enumerable.Range(1, 11).Select(number => $"OP{number:00}"), .. Interventions];

    public static async Task<OperationSheet> OperationAsync(this OrganizationClient person, string id, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        var answer = await person.TryOperationAsync(id, query);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{id}: {answer.Status} {answer.Body}");
        return new OperationSheet(answer.Body);
    }

    /// <param name="query">Further values, each with a leading ampersand.</param>
    public static Task<Answer> TryOperationAsync(this OrganizationClient person, string id, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.GetAsync($"{Path}/{id}?pageSize=100{query}");
    }

    /// <summary>The works behind one count. Without a row it is a count of the totals.</summary>
    public static Task<Answer> TryWorksAsync(
        this OrganizationClient person, string id, string figure, string? row = null, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        var key = row is null ? string.Empty : $"&row={Uri.EscapeDataString(row)}";
        return person.GetAsync($"{Path}/{id}/work-orders?figure={figure}&pageSize=100{key}{query}");
    }
}
