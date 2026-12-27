using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What does not move, and the files with the stock and the ledger.</summary>
public sealed class StockReportTests(DatabaseFixture database) : StockTestBase(database)
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private Guid part;
    private Guid shelf;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        part = await AddPartAsync("OIL-5", new { unit = "Liter", unitCost = 2.75, currency = "EUR" });
        shelf = await AddBinAsync(await AddWarehouseAsync("MAIN"), "A-1");
    }

    [Fact]
    public async Task APartIsSlowWhenNoWorkTookItForTheChosenDays()
    {
        await ReceiveAsync(part, shelf, 4.5m);
        Assert.Empty(await SlowAsync(Admin));

        await AgeAsync(200);
        var row = Assert.Single(await SlowAsync(Admin));
        Assert.Equal(("OIL-5", 4.5m, 2.75m), (TextOf(row, "sku"), NumberOf(row, "onHand"), NumberOf(row, "unitCost")));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("lastIssuedAt").ValueKind);
        Assert.Empty(await SlowAsync(Admin, "?days=365"));
        Assert.Equal(["days"], (await Admin.GetAsync("stock/slow?days=0")).Fields);

        // Another receipt changes nothing. Work that takes some makes it move again.
        await ReceiveAsync(part, shelf, 1);
        Assert.Single(await SlowAsync(Admin));
        await UseAsync(await CreateWorkAsync(), 1);
        Assert.Empty(await SlowAsync(Admin));
        await AgeAsync(200);
        Assert.NotEqual(
            JsonValueKind.Null, Assert.Single(await SlowAsync(Admin)).GetProperty("lastIssuedAt").ValueKind);
    }

    [Fact]
    public async Task SlowPartsShowCostsAndStoresOnlyToWhoeverMaySeeThem()
    {
        await ReceiveAsync(part, shelf, 2);
        await AgeAsync(200);
        var technician = (await SignInAsync("tech", Role.Technician)).Client;
        var far = (await SignInAtAsync("far", await Admin.AddFacilityAsync("NORTH"), Role.StoreKeeper)).Client;

        Assert.Equal(
            JsonValueKind.Null, Assert.Single(await SlowAsync(technician)).GetProperty("unitCost").ValueKind);
        Assert.Empty(await SlowAsync(far));
    }

    [Fact]
    public async Task TheStockIsWrittenIntoAFile()
    {
        await ReceiveAsync(part, shelf, 4.5m);

        using var file = await DownloadAsync("export?format=Csv&language=en");
        var lines = Lines(await file.Content.ReadAsByteArrayAsync(Token));

        Assert.Equal("text/csv", file.Content.Headers.ContentType?.MediaType);
        Assert.True(file.Headers.CacheControl?.NoStore);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("SKU;Part;Unit;", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("OIL-5;Part OIL-5;Liter;", lines[1], StringComparison.Ordinal);
        Assert.EndsWith("Store MAIN;A-1;4.5;0;4.5;2.75;EUR", lines[1], StringComparison.Ordinal);
    }

    /// <summary>Quantities stay numbers in a workbook, and its second sheet says what was chosen.</summary>
    [Fact]
    public async Task AWorkbookHasNumbersAndItsFilters()
    {
        await ReceiveAsync(part, shelf, 4.5m);

        using var response = await DownloadAsync($"export?format=Xlsx&language=en&partId={part}");
        var file = await response.Content.ReadAsByteArrayAsync(Token);

        var quantity = Read(file, "sheet1")[1][6];
        Assert.Null(quantity.Attribute("t"));
        Assert.Equal(4.5m, decimal.Parse(quantity.Value, CultureInfo.InvariantCulture));
        Assert.Contains(Read(file, "sheet2"), row => row[0].Value == "Part" && row[1].Value == "OIL-5");
    }

    [Fact]
    public async Task AFileHasNoCostsForWhoeverMayNotSeeThem()
    {
        await ReceiveAsync(part, shelf, 4);
        var technician = await SignInAsync("tech", Role.Technician);

        foreach (var name in new[] { "export", "movements/export" })
        {
            using var file = await DownloadAsync($"{name}?format=Csv&language=en", technician.Email);
            var lines = Lines(await file.Content.ReadAsByteArrayAsync(Token));
            Assert.Equal(2, lines.Length);
            Assert.DoesNotContain("2.75", lines[1], StringComparison.Ordinal);
            Assert.DoesNotContain("EUR", lines[1], StringComparison.Ordinal);
        }

        var requester = await SignInAsync("guest", Role.Requester);
        using var refused = await DownloadAsync("export?format=Csv", requester.Email);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    /// <summary>The file of the ledger leaves out what the list leaves out.</summary>
    [Fact]
    public async Task TheLedgerInAFileNeverTellsOfHiddenSensitiveWork()
    {
        await ReceiveAsync(part, shelf, 5);
        var handler = await SignInAsync("handler", Role.Planner);
        var category = (await Admin.PostAsync("request-categories", new { name = "Private", priority = "High" })).Id;
        var secret = (await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Private",
            description = "Private.",
        })).Id;
        await UseAsync(secret, 1);
        Assert.Equal(2, (await LedgerAsync()).Length - 1);
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member))).Status);

        var own = Assert.Single((await LedgerAsync())[1..]);
        Assert.Contains(";Received;OIL-5;", own, StringComparison.Ordinal);
        Assert.Contains(await LedgerAsync(handler.Email), line => line.Contains(";Issued;OIL-5;", StringComparison.Ordinal));
    }

    private static async Task<IReadOnlyList<JsonElement>> SlowAsync(OrganizationClient person, string query = "") =>
        ItemsOf(await person.ReadAsync($"stock/slow{query}"));

    /// <summary>Moves the ledger into the past, because a session would end if the clock went on that far.</summary>
    private Task<object?> AgeAsync(int days) => Organization.ExecuteAsync(
        "UPDATE org.stock_movements SET moved_at = moved_at - $2 * interval '1 day' WHERE part_id = $1", part, days);

    private async Task UseAsync(Guid work, decimal quantity)
    {
        var held = await Admin.PostAsync(
            "stock/reserve", new { workOrderId = work, partId = part, binId = shelf, quantity });
        Assert.True(held.Status == HttpStatusCode.Created, $"reserve: {held.Status} {held.Body}");
        var issued = await Admin.PostAsync("stock/issue", new { reservationId = held.Id, quantity });
        Assert.Equal(HttpStatusCode.OK, issued.Status);
    }

    private async Task<string[]> LedgerAsync(string? email = null)
    {
        using var file = await DownloadAsync("movements/export?format=Csv&language=en", email);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        return Lines(await file.Content.ReadAsByteArrayAsync(Token));
    }

    private async Task<HttpResponseMessage> DownloadAsync(string address, string? email = null)
    {
        using var browser = email is null
            ? await Api.SignInAsync(Organization)
            : await Api.SignInAsync(Organization, email);
        return await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/stock/{address}");
    }

    private static string[] Lines(byte[] file) =>
        Encoding.UTF8.GetString(file[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private static List<List<XElement>> Read(byte[] file, string sheet)
    {
        using var archive = new ZipArchive(new MemoryStream(file));
        using var stream = archive.GetEntry($"xl/worksheets/{sheet}.xml")!.Open();
        return [.. XDocument.Load(stream).Descendants(Main + "row").Select(row => row.Elements().ToList())];
    }
}
