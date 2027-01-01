using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>What an analysis tool reads with its key: the figures of the reports, frozen for the time of one reading.</summary>
[Collection(nameof(RunsAlone))]
public sealed class DatasetTests(DatabaseFixture database) : WebhookTestBase(database)
{
    private const string Datasets = "analytics/datasets";
    private const string Opened = $"{Datasets}/R01/rows";
    private const string Stock = $"{Datasets}/R34/rows";

    private static readonly string[] WithoutCosts = ["ReadDatasets"];
    private static readonly (HttpStatusCode, string) EndedCursor = (HttpStatusCode.Conflict, "integration.cursor_ended");

    /// <summary>A14: what the figures mean stands beside them.</summary>
    [Fact]
    public async Task TheDictionaryNamesOrganizationZoneUnitAndDefinition()
    {
        var connection = await ConnectAsync(scopes: WithoutCosts);

        var dictionary = (await SucceedAsync(FetchAsync(connection, $"{Datasets}?language=en"))).Body;

        Assert.Equal(1, NumberOf(dictionary, "version"));
        Assert.Equal(Organization.Id, IdOf(dictionary, "organizationId"));
        Assert.Equal(Api.Clock.GetUtcNow(), dictionary.GetProperty("readAt").GetDateTimeOffset(), TimeSpan.FromSeconds(1));
        var site = Assert.Single(RowsOf(dictionary, "sites"));
        Assert.Equal(Organization.FacilityId, IdOf(site));
        Assert.False(string.IsNullOrEmpty(TextOf(site, "timeZone")));
        var opened = DatasetOf(dictionary, "R01");
        Assert.Equal(("Count", "Sum", "work_orders", "created_at"), (
            TextOf(opened, "unit"), TextOf(opened, "fold"), TextOf(opened, "source"), TextOf(opened, "timeField")));
        Assert.False(string.IsNullOrEmpty(TextOf(opened, "definition")));
        Assert.Equal(30, NumberOf(opened, "usualDays"));
    }

    /// <summary>A14-T: whoever has no right on costs gets neither the column nor a dataset that is made of money.</summary>
    [Fact]
    public async Task AConnectionWithoutTheRightOnCostsGetsNoPrice()
    {
        await StockAPartAsync(4);
        var plain = await ConnectAsync("plain", WithoutCosts);
        var costs = await ConnectAsync("costs", ["ReadDatasets", "ReadCosts"]);

        var hidden = (await SucceedAsync(FetchAsync(plain, Stock))).Body;
        var shown = (await SucceedAsync(FetchAsync(costs, Stock))).Body;

        Assert.DoesNotContain("price", hidden.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("currency", hidden.ToString(), StringComparison.OrdinalIgnoreCase);
        var row = Assert.Single(RowsOf(shown, "rows"));
        Assert.Equal((4m, 12.5m, "EUR"), (NumberOf(row, "value"), NumberOf(row, "price"), TextOf(row, "currency")));
        Assert.Contains("price", TextsOf(shown, "columns"));
        var money = RowsOf((await SucceedAsync(FetchAsync(costs, Datasets))).Body, "datasets")
            .Where(dataset => TextOf(dataset, "unit") == "Money").Select(dataset => TextOf(dataset, "id")!).ToList();
        Assert.NotEmpty(money);
        var open = RowsOf((await SucceedAsync(FetchAsync(plain, Datasets))).Body, "datasets");
        Assert.DoesNotContain(open, dataset => money.Contains(TextOf(dataset, "id")!));
        Assert.Equal(MissingScope, (await FetchAsync(plain, $"{Datasets}/{money[0]}/rows")).Refusal);
    }

    /// <summary>A14-T: the rows add up to the total of the screen at the same moment.</summary>
    [Fact]
    public async Task TheRowsAddUpToTheReportOfTheScreen()
    {
        await AddWorkAsync(Organization.FacilityId, 5);
        await StockAPartAsync(4);
        var connection = await ConnectAsync();

        foreach (var id in new[] { "R01", "R34" })
        {
            var screen = await Admin.ReadAsync($"report-catalogue/{id}");
            var (rows, first) = await ReadAllAsync(connection, $"{Datasets}/{id}/rows", 2);

            Assert.Equal(screen.GetProperty("totals").ToString(), first.GetProperty("totals").ToString());
            var total = Assert.Single(RowsOf(screen, "totals"));
            Assert.Equal(NumberOf(total, "value"), rows.Sum(row => NumberOf(row, "value")));
            Assert.Equal((TextOf(screen, "from"), TextOf(screen, "to")), (TextOf(first, "from"), TextOf(first, "to")));
        }
    }

    [Fact]
    public async Task ThePagesFitTogetherAlthoughTheRecordsChange()
    {
        await AddWorkAsync(Organization.FacilityId, 3);
        var connection = await ConnectAsync();
        var first = (await SucceedAsync(FetchAsync(connection, $"{Opened}?pageSize=2"))).Body;
        await AddWorkAsync(Organization.FacilityId, 2);

        var second = (await SucceedAsync(
            FetchAsync(connection, $"{Opened}?pageSize=2&cursor={TextOf(first, "nextCursor")}"))).Body;

        Assert.Equal(TextOf(first, "readAt"), TextOf(second, "readAt"));
        Assert.Null(TextOf(second, "nextCursor"));
        Assert.Equal(3, NumberOf(second, "rowCount"));
        Assert.Equal(3, RowsOf(first, "rows").Concat(RowsOf(second, "rows")).Select(row => TextOf(row, "key")).Distinct().Count());
    }

    [Fact]
    public async Task TheCursorOfChangesNamesWhatCameWhatChangedAndWhatWent()
    {
        var works = await AddWorkAsync(Organization.FacilityId, 3);
        var connection = await ConnectAsync();
        var first = (await SucceedAsync(FetchAsync(connection, Opened))).Body;
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = 'Renamed' WHERE id = $1", works[0]);
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET created_at = created_at - interval '90 days' WHERE id = $1", works[1]);
        var added = (await AddWorkAsync(Organization.FacilityId, 1))[0];

        var changes = (await SucceedAsync(
            FetchAsync(connection, $"{Opened}?since={TextOf(first, "changeCursor")}"))).Body;

        Assert.Equal(
            new[] { (works[0], "Changed"), (works[1], "Removed"), (added, "Added") }.OrderBy(row => row.Item2),
            RowsOf(changes, "rows").Select(row => (IdOf(row), TextOf(row, "change")!)).OrderBy(row => row.Item2));
        var none = (await SucceedAsync(
            FetchAsync(connection, $"{Opened}?since={TextOf(changes, "changeCursor")}"))).Body;
        Assert.Empty(RowsOf(none, "rows"));
        Assert.Equal(3, NumberOf(Assert.Single(RowsOf(none, "totals")), "value"));
    }

    /// <summary>I1-E: a key whose right was taken away does not reach the next page.</summary>
    [Fact]
    public async Task ARevokedKeyDoesNotReachTheNextPage()
    {
        await AddWorkAsync(Organization.FacilityId, 3);
        var connection = await ConnectAsync();
        var first = (await SucceedAsync(FetchAsync(connection, $"{Opened}?pageSize=1"))).Body;

        await RevokeAsync(connection);

        Assert.Equal(
            InvalidKey, (await FetchAsync(connection, $"{Opened}?cursor={TextOf(first, "nextCursor")}")).Refusal);
        Assert.Equal(0, await CountAsync("dataset_snapshots"));
    }

    [Fact]
    public async Task AConnectionReadsOnlyItsSites()
    {
        var second = await Admin.AddFacilityAsync("SITE-2");
        await AddWorkAsync(Organization.FacilityId, 2);
        await AddWorkAsync(second, 1);
        var one = await ConnectAsync("one", WithoutCosts, second);
        var both = await ConnectAsync("both", WithoutCosts, Organization.FacilityId, second);

        var (own, _) = await ReadAllAsync(one, Opened, 10);
        var (all, _) = await ReadAllAsync(both, Opened, 10);

        Assert.Equal(second, IdOf(Assert.Single(own), "facilityId"));
        Assert.Equal(3, all.Count);
        Assert.Single((await ReadAllAsync(both, $"{Opened}?facilityId={second}", 10)).Rows);
        Assert.NotEqual(
            HttpStatusCode.OK, (await FetchAsync(one, $"{Opened}?facilityId={Organization.FacilityId}")).Status);
    }

    [Fact]
    public async Task ACursorOpensNothingForAnotherConnectionOrDataset()
    {
        await AddWorkAsync(Organization.FacilityId, 2);
        var connection = await ConnectAsync();
        var first = (await SucceedAsync(FetchAsync(connection, $"{Opened}?pageSize=1"))).Body;
        var cursor = TextOf(first, "nextCursor");
        var neighbour = await ConnectAsync("other");
        var (stranger, abroad) = await StrangerWithSiteAsync();
        var foreign = ConnectionOf(await SucceedAsync(
            stranger.PostAsync(Connectors, ConnectorOf("erp", EveryScope, abroad.FacilityId)), HttpStatusCode.Created));

        Assert.Equal(EndedCursor, (await FetchAsync(neighbour, $"{Opened}?cursor={cursor}")).Refusal);
        Assert.Equal(EndedCursor, (await FetchAsync(foreign, $"{Opened}?cursor={cursor}")).Refusal);
        Assert.Equal(EndedCursor, (await FetchAsync(connection, $"{Stock}?cursor={cursor}")).Refusal);
        Assert.Empty(RowsOf((await SucceedAsync(FetchAsync(foreign, Opened))).Body, "rows"));
    }

    [Fact]
    public async Task AReadingEndsAndTheWorkerDeletesIt()
    {
        await AddWorkAsync(Organization.FacilityId, 1);
        var connection = await ConnectAsync();
        var first = (await SucceedAsync(FetchAsync(connection, Opened))).Body;
        Api.Clock.Advance(TimeSpan.FromDays(8));

        Assert.Equal(
            EndedCursor, (await FetchAsync(connection, $"{Opened}?since={TextOf(first, "changeCursor")}")).Refusal);
        await SweepAsync();

        Assert.Equal(0, await CountAsync("dataset_snapshots"));
    }

    [Fact]
    public async Task WrongQuestionsAreRefused()
    {
        var connection = await ConnectAsync();
        var sender = await ConnectAsync("sender", ["SendOrders"]);

        Assert.Equal(MissingScope, (await FetchAsync(sender, Datasets)).Refusal);
        Assert.Equal(MissingScope, (await FetchAsync(sender, Opened)).Refusal);
        Assert.Equal(InvalidKey, (await CallAsync(HttpMethod.Get, Datasets, null)).Refusal);
        Assert.Equal(HttpStatusCode.NotFound, (await FetchAsync(connection, $"{Datasets}/R99/rows")).Status);
        foreach (var wrong in new[] { "cursor=nothing", "pageSize=0", "pageSize=1001", "since=nothing" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await FetchAsync(connection, $"{Opened}?{wrong}")).Status);
        }

        var first = (await SucceedAsync(FetchAsync(connection, Opened))).Body;
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await FetchAsync(connection, $"{Opened}?since={TextOf(first, "changeCursor")}&from=2026-01-01")).Status);
    }

    private static JsonElement DatasetOf(JsonElement dictionary, string id) =>
        Assert.Single(RowsOf(dictionary, "datasets"), row => TextOf(row, "id") == id);

    private async Task<List<Guid>> AddWorkAsync(Guid site, int count)
    {
        var ids = new List<Guid>();
        for (var index = 0; index < count; index++)
        {
            ids.Add((await SucceedAsync(
                Admin.PostAsync("work-orders", new
                {
                    facilityId = site,
                    workTypeId = WorkType,
                    priority = "Medium",
                    title = "Pump",
                    description = "What has to be done.",
                    assignment = new { },
                }), HttpStatusCode.Created)).Id);
        }

        return ids;
    }

    private async Task StockAPartAsync(int quantity)
    {
        var part = (await SucceedAsync(
            Admin.PostAsync("parts", new { sku = "GSK-1", name = "Gasket", unit = "Piece", unitCost = 12.5, currency = "EUR" }),
            HttpStatusCode.Created)).Body.GetProperty("part");
        await SucceedAsync(Admin.PostAsync("stock/receive", new { partId = IdOf(part), binId = Shelf, quantity }));
    }

    private async Task<(List<JsonElement> Rows, JsonElement First)> ReadAllAsync(Connection connection, string path, int size)
    {
        var start = path.Contains('?', StringComparison.Ordinal) ? $"{path}&pageSize={size}" : $"{path}?pageSize={size}";
        var first = (await SucceedAsync(FetchAsync(connection, start))).Body;
        var rows = RowsOf(first, "rows").ToList();
        for (var cursor = TextOf(first, "nextCursor"); cursor is not null;)
        {
            var page = (await SucceedAsync(
                FetchAsync(connection, $"{path.Split('?')[0]}?pageSize={size}&cursor={cursor}"))).Body;
            rows.AddRange(RowsOf(page, "rows"));
            cursor = TextOf(page, "nextCursor");
        }

        return (rows, first);
    }
}
