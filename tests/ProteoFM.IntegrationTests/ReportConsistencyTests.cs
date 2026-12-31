using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Reports;
using UglyToad.PdfPig;

namespace ProteoFM.IntegrationTests;

/// <summary>One question has one answer, however people look at it.</summary>
public sealed class ReportConsistencyTests(DatabaseFixture database) : ReportTestBase(database)
{
    private const string Report = "R01";
    private const int NameColumn = 0;
    private const int ValueColumn = 6;

    [Fact]
    public async Task TheSameFilterGivesTheSameRowsAndTotalInTheDetailTheCardAndEveryFile()
    {
        var far = await AddSiteAsync("FAR");
        foreach (var title in new[] { "Alpha", "Bravo", "Charlie" })
        {
            await AddWorkAsync(Organization.FacilityId, title);
        }

        await AddWorkAsync(far, "Delta");
        var hidden = await AddWorkAsync(Organization.FacilityId, "Echo");
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET created_at = created_at - interval '10 days' WHERE id = $1", hidden);
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var filter = $"&facilityId={Organization.FacilityId}&from={Text(today.AddDays(-2))}&to={Text(today.AddDays(2))}";

        var detail = await Admin.ReportAsync(Report, filter);
        var csv = await ReadCsvAsync(filter);
        var (sheet, summary) = await ReadXlsxAsync(filter);
        var pdf = await ReadPdfAsync(filter);
        var card = await ReadCardAsync(filter);

        var names = detail.Names.Order().ToList();
        Assert.Equal(["Alpha", "Bravo", "Charlie"], detail.Titles.Order());
        Assert.Equal(3, detail.Value);
        Assert.Equal(names, csv.Select(row => row[NameColumn]).Order());
        Assert.Equal(detail.Value, csv.Sum(row => decimal.Parse(row[ValueColumn], CultureInfo.InvariantCulture)));
        Assert.Equal(names, sheet.Select(row => row[NameColumn]).Order());
        Assert.Equal(detail.Value, sheet.Sum(row => decimal.Parse(row[ValueColumn], CultureInfo.InvariantCulture)));
        Assert.Equal(detail.Value, decimal.Parse(summary[^1][^1], CultureInfo.InvariantCulture));
        Assert.Equal((names.Count, detail.Value), card);

        var texts = ReportTexts.Languages["en"];
        var unit = texts.Units[ReportUnit.Count];
        Assert.Contains(Tight($"{texts.Total} ({unit}): 3"), pdf, StringComparison.Ordinal);
        Assert.All(names, name => Assert.Contains(Tight(name!), pdf, StringComparison.Ordinal));
        Assert.DoesNotContain("Delta", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("Echo", pdf, StringComparison.Ordinal);
    }

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Tight(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal);

    private Task<byte[]> ExportAsync(string format, string filter) =>
        Admin.ReadBytesAsync($"{ReportReader.Catalogue}/{Report}/export?format={format}&language=en{filter}");

    private async Task<List<string[]>> ReadCsvAsync(string filter)
    {
        var text = Encoding.UTF8.GetString(await ExportAsync("Csv", filter));
        return [.. text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.Split(';'))];
    }

    /// <summary>The rows, and the sheet with the filters whose last line is the total.</summary>
    private async Task<(List<List<string>> Rows, List<List<string>> Summary)> ReadXlsxAsync(string filter)
    {
        await using var archive = new ZipArchive(new MemoryStream(await ExportAsync("Xlsx", filter)));
        return ([.. ReadSheet("sheet1").Skip(1)], ReadSheet("sheet2"));

        List<List<string>> ReadSheet(string name)
        {
            using var stream = archive.GetEntry($"xl/worksheets/{name}.xml")!.Open();
            return
            [
                .. XDocument.Load(stream).Descendants().Where(node => node.Name.LocalName == "row")
                    .Select(row => row.Elements().Select(cell => cell.Value).ToList()),
            ];
        }
    }

    private async Task<string> ReadPdfAsync(string filter)
    {
        using var document = PdfDocument.Open(await ExportAsync("Pdf", filter));
        return Tight(string.Concat(document.GetPages().SelectMany(page => page.Letters).Select(letter => letter.Value)));
    }

    /// <summary>The same question as a card of a dashboard.</summary>
    private async Task<(int Rows, decimal? Value)> ReadCardAsync(string filter)
    {
        var card = Guid.NewGuid();
        var board = await Admin.PostAsync("dashboards", new
        {
            name = "Work",
            cards = new[]
            {
                new
                {
                    id = card,
                    reportId = Report,
                    shape = "Number",
                    measure = "Value",
                    size = "Small",
                    color = "Neutral",
                    filter = new { },
                },
            },
        });
        var result = (await Admin.ReadAsync($"dashboards/{board.Id}/cards/{card}?pageSize=100{filter}")).GetProperty("result");
        var total = Assert.Single(result.GetProperty("totals").EnumerateArray());
        return (result.GetProperty("rows").GetProperty("total").GetInt32(), ReadReport.NumberOf(total, "value"));
    }
}
