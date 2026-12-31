using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>One answer of a report. Its totals were compared with its rows before.</summary>
internal sealed record ReadReport(JsonElement Body, IReadOnlyList<JsonElement> Totals, IReadOnlyList<JsonElement> Rows)
{
    /// <summary>The only total.</summary>
    public JsonElement Total => Assert.Single(Totals);

    public decimal? Value => NumberOf(Total, "value");

    public (decimal? Value, decimal? Numerator, decimal? Denominator) Share =>
        (Value, NumberOf(Total, "numerator"), NumberOf(Total, "denominator"));

    public bool HasGaps => Total.GetProperty("hasGaps").GetBoolean();

    public string? Unit => Total.GetProperty("unit").GetString();

    public IEnumerable<string?> Names => Rows.Select(row => row.GetProperty("name").GetString());

    /// <summary>The titles of work, whose names begin with its number.</summary>
    public IEnumerable<string> Titles => Names.Select(TitleOf);

    public static string TitleOf(string? name)
    {
        Assert.Matches(@"^\d{4}-\d{5} ", name);
        return name![(name!.IndexOf(' ', StringComparison.Ordinal) + 1)..];
    }

    public static decimal? NumberOf(JsonElement row, string name) =>
        row.GetProperty(name) is { ValueKind: not JsonValueKind.Null } value ? value.GetDecimal() : null;
}

internal static class ReportReader
{
    public const string Catalogue = "report-catalogue";

    /// <summary>Reads a report and holds each total against the rows of the same answer.</summary>
    /// <param name="query">Further filters, each with its ampersand.</param>
    public static async Task<ReadReport> ReportAsync(this OrganizationClient person, string id, string query = "")
    {
        var body = await person.ReadAsync($"{Catalogue}/{id}?pageSize=100{query}");
        var page = body.GetProperty("rows");
        IReadOnlyList<JsonElement> rows = [.. page.GetProperty("items").EnumerateArray()];
        IReadOnlyList<JsonElement> totals = [.. body.GetProperty("totals").EnumerateArray()];
        Assert.Equal(rows.Count, page.GetProperty("total").GetInt32());
        Assert.Equal(rows.Count, totals.Sum(total => total.GetProperty("rows").GetInt32()));
        foreach (var total in totals)
        {
            var known = rows.Where(row => row.GetProperty("unit").GetString() == total.GetProperty("unit").GetString()
                && ReadReport.NumberOf(row, "numerator") is not null).ToList();
            Assert.Equal(known.Sum(row => ReadReport.NumberOf(row, "numerator")), ReadReport.NumberOf(total, "numerator"));
            Assert.Equal(
                known.Sum(row => ReadReport.NumberOf(row, "denominator")), ReadReport.NumberOf(total, "denominator"));
        }

        return new ReadReport(body, totals, rows);
    }
}
