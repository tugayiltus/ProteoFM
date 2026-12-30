using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What an outside system sends has its effect once, in its organization and in the right order.</summary>
public sealed class InboxTests(DatabaseFixture database) : IntegrationTestBase(database)
{
    private const int MostFailed = 2;

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings) { ["Integrations:MostFailedEvents"] = $"{MostFailed}" };

    [Fact]
    public async Task ARepeatedEntryMakesNoSecondOrder()
    {
        var connection = await ConnectAsync();

        var first = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1")));
        var second = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1")));

        Assert.Equal("Applied", TextOf(first.Body, "state"));
        Assert.False(first.Body.GetProperty("isRepeated").GetBoolean());
        Assert.True(second.Body.GetProperty("isRepeated").GetBoolean());
        Assert.Equal(IdOf(first.Body, "purchaseOrderId"), IdOf(second.Body, "purchaseOrderId"));
        Assert.Equal(1, await CountAsync("purchase_orders"));
        Assert.Equal("Draft", await StateOfAsync(IdOf(first.Body, "purchaseOrderId")));
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "idempotency.mismatch"),
            (await SendEventAsync(connection, OrderEvent("PO-1", quantity: 9))).Refusal);
    }

    [Fact]
    public async Task EntriesThatComeAtTheSameMomentMakeOneOrder()
    {
        var connection = await ConnectAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            SendEventAsync(connection, OrderEvent("PO-1"))));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Single(answers, answer => !answer.Body.GetProperty("isRepeated").GetBoolean());
        Assert.Equal(1, await CountAsync("purchase_orders"));
    }

    [Fact]
    public async Task ANewVersionChangesTheDraftAndALateOneIsOnlyMarked()
    {
        var connection = await ConnectAsync();
        var order = IdOf((await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1")))).Body, "purchaseOrderId");

        var newer = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", version: 3, quantity: 7)));
        var late = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", version: 2, quantity: 5)));

        Assert.Equal(order, IdOf(newer.Body, "purchaseOrderId"));
        Assert.Equal("OutOfOrder", TextOf(late.Body, "state"));
        Assert.Equal(7, await QuantityOfAsync(order));
        Assert.Equal(1, await CountAsync("purchase_orders"));
        Assert.Equal(IdOf(late.Body), IdOf(Assert.Single(ItemsOf(await Admin.ReadAsync($"{Inbox}?state=OutOfOrder")))));
    }

    [Fact]
    public async Task AVersionThatComesAfterTheOrderWasSubmittedChangesNothing()
    {
        var connection = await ConnectAsync();
        var order = IdOf((await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1")))).Body, "purchaseOrderId");
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "submit"));

        var refused = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", version: 2, quantity: 7)));

        Assert.Equal("Failed", TextOf(refused.Body, "state"));
        Assert.Equal("purchase.wrong_status", TextOf(refused.Body, "error"));
        Assert.Equal(4, await QuantityOfAsync(order));
    }

    [Fact]
    public async Task AFailedEntryLeavesNothingBehindAndIsReplayedOnce()
    {
        var connection = await ConnectAsync();
        var failed = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", sku: "NEW-1")));
        Assert.Equal("Failed", TextOf(failed.Body, "state"));
        Assert.Equal("validation.failed", TextOf(failed.Body, "error"));
        Assert.Equal(["order.lines[0].sku: not_supported"], TextsOf(failed.Body, "errorFields"));
        Assert.Equal(0, await CountAsync("purchase_orders"));
        await AddPartAsync("NEW-1");

        var step = $"{Inbox}/{IdOf(failed.Body)}/replay";
        var version = await VersionOfAsync("inbox_events", IdOf(failed.Body));
        var replayed = await SucceedAsync(Admin.PostAsync(step, new { version }));

        Assert.Equal("Applied", TextOf(replayed.Body, "state"));
        Assert.Equal(2, replayed.Body.GetProperty("attempts").GetInt32());
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await Admin.PostAsync(step, new { version })).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "integration.not_failed"),
            (await Admin.PostAsync(step, new { version = replayed.Version })).Refusal);
        Assert.Equal(1, await CountAsync("purchase_orders"));
    }

    [Fact]
    public async Task AFailedEntryIsNotReplayedOverANewerOne()
    {
        var connection = await ConnectAsync();
        var failed = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", sku: "NEW-1")));
        var newer = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", version: 2, quantity: 7)));
        await AddPartAsync("NEW-1");

        var version = await VersionOfAsync("inbox_events", IdOf(failed.Body));
        var replayed = await SucceedAsync(Admin.PostAsync($"{Inbox}/{IdOf(failed.Body)}/replay", new { version }));

        Assert.Equal("OutOfOrder", TextOf(replayed.Body, "state"));
        Assert.Equal(7, await QuantityOfAsync(IdOf(newer.Body, "purchaseOrderId")));
    }

    [Fact]
    public async Task TheSameOutsideKeyInTwoOrganizationsNeverMixes()
    {
        var connection = await ConnectAsync();
        var ours = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1")));
        var (stranger, other) = await StrangerWithSiteAsync();
        var theirKey = ConnectionOf(await SucceedAsync(
            stranger.PostAsync(Connectors, ConnectorOf("erp", EveryScope, other.FacilityId)), HttpStatusCode.Created));

        // The other organization has no part with this number, so its entry fails and touches nothing here.
        var theirs = await SucceedAsync(SendEventAsync(theirKey, OrderEvent("PO-1", version: 2, site: other.FacilityId)));

        Assert.False(theirs.Body.GetProperty("isRepeated").GetBoolean());
        Assert.Equal("Failed", TextOf(theirs.Body, "state"));
        Assert.Equal(4, await QuantityOfAsync(IdOf(ours.Body, "purchaseOrderId")));
        Assert.Equal(IdOf(theirs.Body), IdOf(Assert.Single(ItemsOf(await stranger.ReadAsync(Inbox)))));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"{Inbox}/{IdOf(ours.Body)}")).Status);
        Assert.Equal(MissingScope, (await SendEventAsync(theirKey, OrderEvent("PO-2"))).Refusal);
    }

    [Fact]
    public async Task AKeySendsOnlyWhatItsScopesAndSitesAllow()
    {
        var second = await Admin.AddFacilityAsync("B2");
        var reader = await ConnectAsync("reader", ["ReadDatasets"]);
        var sender = await ConnectAsync("sender", ["SendOrders"]);

        Assert.Equal(MissingScope, (await SendEventAsync(reader, OrderEvent("PO-1"))).Refusal);
        Assert.Equal(MissingScope, (await SendEventAsync(sender, OrderEvent("PO-1", site: second))).Refusal);
        Assert.Equal(
            MissingScope,
            (await PushAsync(reader, $"{Inbox}/compare", new { kind = "Order", items = Array.Empty<object>() })).Refusal);
        Assert.Equal(["version"], (await SendEventAsync(sender, OrderEvent("PO-1", version: 0))).Fields);
        Assert.Equal(0, await CountAsync("inbox_events"));
    }

    [Fact]
    public async Task TooManyFailedEntriesHoldNewOnesBack()
    {
        var connection = await ConnectAsync();
        var failed = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", sku: "NEW-1")));
        await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-2", sku: "NEW-1")));

        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, "integration.busy"),
            (await SendEventAsync(connection, OrderEvent("PO-3"))).Refusal);
        Assert.True((await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", sku: "NEW-1"))))
            .Body.GetProperty("isRepeated").GetBoolean());

        var version = await VersionOfAsync("inbox_events", IdOf(failed.Body));
        await SucceedAsync(Admin.PostAsync($"{Inbox}/{IdOf(failed.Body)}/dismiss", new { version }));
        Assert.Equal("Applied", TextOf((await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-3")))).Body, "state"));
    }

    [Fact]
    public async Task ASyncThatIsCutInTheMiddleIsRepeatedWithoutDoubles()
    {
        var connection = await ConnectAsync();
        string[] keys = ["PO-1", "PO-2", "PO-3", "PO-4"];
        foreach (var key in keys.Take(2))
        {
            await SucceedAsync(SendEventAsync(connection, OrderEvent(key)));
        }

        await RevokeAsync(connection);
        Assert.Equal(InvalidKey, (await SendEventAsync(connection, OrderEvent("PO-3"))).Refusal);

        // The next connection of the same system goes on where the first one stopped.
        var next = await ConnectAsync();
        foreach (var key in keys)
        {
            await SucceedAsync(SendEventAsync(next, OrderEvent(key)));
        }

        Assert.Equal(keys.Length, await CountAsync("purchase_orders"));
        Assert.Equal(keys.Length, await CountAsync("inbox_events"));
    }

    [Fact]
    public async Task TheComparisonNamesEveryDifference()
    {
        var connection = await ConnectAsync();
        await SucceedAsync(SendEventAsync(connection, OrderEvent("SAME")));
        await SucceedAsync(SendEventAsync(connection, OrderEvent("OLDER")));
        await SucceedAsync(SendEventAsync(connection, OrderEvent("NEWER", version: 5)));
        await SucceedAsync(SendEventAsync(connection, OrderEvent("FAILED", sku: "NEW-1")));
        await SucceedAsync(SendEventAsync(connection, OrderEvent("UNKNOWN")));

        var answer = await SucceedAsync(PushAsync(connection, $"{Inbox}/compare", new
        {
            kind = "Order",
            since = Api.Clock.GetUtcNow().AddDays(-1),
            items = new[]
            {
                new { key = "SAME", version = 1 }, new { key = "OLDER", version = 2 }, new { key = "NEWER", version = 4 },
                new { key = "FAILED", version = 1 }, new { key = "MISSING", version = 1 },
            },
        }));

        Assert.Equal(
            ["FAILED NotApplied", "MISSING Missing", "NEWER Newer", "OLDER Older", "UNKNOWN Unknown"],
            RowsOf(answer.Body, "differences").Select(row => $"{TextOf(row, "key")} {TextOf(row, "kind")}"));
        Assert.Equal(5, await CountAsync("inbox_events"));
    }

    [Fact]
    public async Task OnlyTheAdministratorSeesAndMovesEntries()
    {
        var connection = await ConnectAsync();
        var failed = await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1", sku: "NEW-1")));
        var local = (await SignInAsync("local", Role.FacilityAdmin)).Client;
        foreach (var person in (OrganizationClient[])[local, Buyer.Client])
        {
            Assert.Equal(Forbidden, (await person.GetAsync(Inbox)).Refusal);
            Assert.Equal(Forbidden, (await person.GetAsync($"{Inbox}/{IdOf(failed.Body)}")).Refusal);
            Assert.Equal(
                Forbidden, (await person.PostAsync($"{Inbox}/{IdOf(failed.Body)}/replay", new { version = 1 })).Refusal);
        }

        var read = await Admin.ReadAsync($"{Inbox}/{IdOf(failed.Body)}");
        Assert.Equal("NEW-1", TextOf(
            read.GetProperty("content").GetProperty("order").GetProperty("lines")[0], "sku"));
    }

    private async Task<decimal> QuantityOfAsync(Guid order)
    {
        JsonElement version = RowsOf(await ReadOrderAsync(order), "versions")[0];
        return NumberOf(Assert.Single(RowsOf(version, "lines")), "quantity");
    }
}
