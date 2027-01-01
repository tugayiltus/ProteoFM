using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>What goes out is signed, repeated for a while and then waits in the queue of errors.</summary>
[Collection(nameof(RunsAlone))]
public sealed class WebhookTests(DatabaseFixture database) : WebhookTestBase(database)
{
    private const int MostAttempts = 6;

    // Shorter than the time that the product gives a receiver.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    [Fact]
    public async Task ASentOrderReachesTheSystemSignedAndWithoutPrices()
    {
        var connection = await ConnectAsync();
        var secret = await ListenAsync(connection, "OrderSent", "OrderCancelled");
        var order = IdOf((await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1")))).Body, "purchaseOrderId");
        // An order of a connection belongs to whoever made the connection, so the administrator may not approve it.
        await SendAsync(order, (await SignInAsync("chief", Role.FacilityAdmin)).Client);

        await DeliverAsync();

        var message = Assert.Single(Receiver.Messages);
        Assert.Equal(new Uri(Address), message.Address);
        var signature = message.Headers["X-ProteoFM-Signature"];
        var time = long.Parse(
            signature.Split(',')[0]["t=".Length..], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(WebhookSecrets.Sign(secret, DateTimeOffset.FromUnixTimeSeconds(time), message.Text), signature);
        var body = JsonDocument.Parse(message.Text).RootElement;
        Assert.Equal("OrderSent", TextOf(body, "type"));
        Assert.Equal("erp", TextOf(body, "sourceSystem"));
        Assert.Equal(message.Headers["X-ProteoFM-Delivery"], TextOf(body, "id"));
        var told = body.GetProperty("order");
        Assert.Equal(order, IdOf(told));
        Assert.Equal("PO-1", TextOf(told, "externalKey"));
        Assert.Equal("V-1", TextOf(told, "supplierCode"));
        var line = Assert.Single(told.GetProperty("lines").EnumerateArray());
        Assert.Equal(("FLT-1", 4m), (TextOf(line, "sku"), line.GetProperty("quantity").GetDecimal()));
        Assert.DoesNotContain("price", message.Text, StringComparison.OrdinalIgnoreCase);

        await SucceedAsync(MoveOrderAsync(Admin, order, "cancel", "Not needed"));
        await DeliverAsync();
        Assert.Equal(
            "OrderCancelled", TextOf(JsonDocument.Parse(Receiver.Messages[^1].Text).RootElement, "type"));
        Assert.All(
            ItemsOf(await Admin.ReadAsync(Deliveries)), row => Assert.Equal("Sent", TextOf(row, "state")));
    }

    [Fact]
    public async Task OnlyASystemWithTheSiteAndTheEventIsTold()
    {
        var elsewhere = await Admin.AddFacilityAsync("Annex");
        await ListenAsync(await ConnectAsync("elsewhere", null, elsewhere), OrderSent);
        await ListenAsync(await ConnectAsync("other-event"), "OrderCancelled");
        await ListenAsync(await ConnectAsync("told"), OrderSent);
        var (stranger, _) = await StrangerWithSiteAsync();

        await SendOrderAsync(LineOf(4));
        await DeliverAsync();

        var message = Assert.Single(Receiver.Messages);
        Assert.Equal("told", TextOf(JsonDocument.Parse(message.Text).RootElement, "sourceSystem"));
        var delivery = IdOf(Assert.Single(ItemsOf(await Admin.ReadAsync(Deliveries))));
        Assert.Empty(ItemsOf(await stranger.ReadAsync(Deliveries)));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"{Deliveries}/{delivery}")).Status);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await stranger.PostAsync($"{Deliveries}/{delivery}/replay", new { version = 1 })).Status);
    }

    [Fact]
    public async Task AMessageThatFailsIsRepeatedAfterGrowingWaitsAndThenWaitsForAPerson()
    {
        await ListenAsync(await ConnectAsync(), OrderSent);
        Receiver.Answer = (HttpStatusCode.InternalServerError, "broken");
        await SendOrderAsync(LineOf(4));
        await DeliverAsync();
        var first = await OnlyDeliveryAsync();
        Assert.Equal(("Failed", "Http500"), (TextOf(first, "state"), TextOf(first, "error")));

        var waits = new List<TimeSpan>();
        for (var attempt = 2; attempt <= MostAttempts; attempt++)
        {
            var wait = (await NextTryAsync())!.Value - Api.Clock.GetUtcNow();
            waits.Add(wait);
            await SweepAsync();
            await DeliverAsync();
            Assert.Equal(attempt - 1, Receiver.Messages.Count);

            Api.Clock.Advance(wait);
            await SweepAsync();
            await DeliverAsync();
            Assert.Equal(attempt, Receiver.Messages.Count);
        }

        Assert.Equal(waits.Order(), waits);
        Assert.True(waits[^1] > waits[0] * MostAttempts);
        Assert.Null(await NextTryAsync());

        Admin = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        Receiver.Answer = (HttpStatusCode.OK, "taken");
        var failed = await OnlyDeliveryAsync();
        var path = $"{Deliveries}/{IdOf(failed)}/replay";
        var version = failed.GetProperty("version").GetInt32();
        Assert.Equal(Outdated, (await Admin.PostAsync(path, new { version = version - 1 })).Refusal);
        await SucceedAsync(Admin.PostAsync(path, new { version }));
        await DeliverAsync();

        var sent = await OnlyDeliveryAsync();
        Assert.Equal(("Sent", null), (TextOf(sent, "state"), TextOf(sent, "error")));
        Assert.Single(Receiver.Messages.Select(message => message.Headers["X-ProteoFM-Delivery"]).Distinct());
        Assert.Equal(
            (HttpStatusCode.Conflict, "integration.not_failed"),
            (await Admin.PostAsync(path, new { version = sent.GetProperty("version").GetInt32() })).Refusal);
    }

    [Fact]
    public async Task ANameThatLeadsInsideIsRefusedAtTheMomentOfSending()
    {
        var connection = await ConnectAsync();
        await SucceedAsync(ChangeWebhookAsync(connection.Id, InternalAddress, OrderSent));
        await TestAsync(connection, HttpStatusCode.Created);

        await DeliverAsync(isFake: false);

        var row = await OnlyDeliveryAsync();
        Assert.Equal(("Failed", nameof(InternalAddressException)), (TextOf(row, "state"), TextOf(row, "error")));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("answerStatus").ValueKind);
    }

    [Fact]
    public async Task ARedirectIsAnError()
    {
        var connection = await ConnectAsync();
        await ListenAsync(connection, OrderSent);
        Receiver.Answer = (HttpStatusCode.Redirect, "");
        await TestAsync(connection, HttpStatusCode.Created);

        await DeliverAsync();

        Assert.Single(Receiver.Messages);
        Assert.Equal("Http302", TextOf(await OnlyDeliveryAsync(), "error"));
    }

    [Fact]
    public async Task TheAnswerIsCutAndOnlyTheAdministratorReadsIt()
    {
        var connection = await ConnectAsync();
        await ListenAsync(connection, OrderSent);
        Receiver.Answer = (HttpStatusCode.OK, "a\0" + new string('b', 2000));
        var delivery = IdOf((await TestAsync(connection, HttpStatusCode.Created)).Body);
        await DeliverAsync();

        var details = await Admin.ReadAsync($"{Deliveries}/{delivery}");

        Assert.Equal("a" + new string('b', 498), TextOf(details, "answer"));
        Assert.Equal("Test", TextOf(details.GetProperty("payload"), "type"));
        Assert.False(Assert.Single(ItemsOf(await Admin.ReadAsync(Deliveries))).TryGetProperty("answer", out _));
        foreach (var answer in new[]
        {
            await Buyer.Client.GetAsync(Deliveries),
            await Buyer.Client.GetAsync($"{Deliveries}/{delivery}"),
            await Buyer.Client.PostAsync($"{Deliveries}/{delivery}/replay", new { version = 1 }),
            await Buyer.Client.PostAsync("integrations/test", new { connectorId = connection.Id }),
            await Buyer.Client.PutAsync(
                $"{Connectors}/{connection.Id}/webhook",
                new { version = 1, address = Address, events = OrderSent, newSecret = false }),
        })
        {
            Assert.Equal(Forbidden, answer.Refusal);
        }
    }

    [Fact]
    public async Task OnlyAnApprovedAddressIsTakenAndTheSecretIsShownOnce()
    {
        var connection = await ConnectAsync();
        foreach (var address in new[]
        {
            "http://erp.example.test/hooks", "https://other.example.test/hooks", "https://erp.example.test/hooks?key=1",
            "https://user@erp.example.test/", "not an address",
        })
        {
            Assert.Equal(["address"], (await ChangeWebhookAsync(connection.Id, address, OrderSent)).Fields);
        }

        Assert.Equal(["events"], (await ChangeWebhookAsync(connection.Id, Address, [])).Fields);
        Assert.Equal(["events"], (await ChangeWebhookAsync(connection.Id, Address, ["Test"])).Fields);
        Assert.Equal(["events"], (await ChangeWebhookAsync(connection.Id, null, OrderSent)).Fields);

        var secret = await ListenAsync(connection, OrderSent);
        var same = await SucceedAsync(ChangeWebhookAsync(connection.Id, Address, ["OrderCancelled"]));
        var next = await SucceedAsync(ChangeWebhookAsync(connection.Id, Address, OrderSent, newSecret: true));

        Assert.Null(TextOf(same.Body, "secret"));
        Assert.NotEqual(secret, TextOf(next.Body, "secret"));
        Assert.DoesNotContain(
            TextOf(next.Body, "secret")!, (await Admin.ReadAsync(Connectors)).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AClosedConnectionIsToldNothingMore()
    {
        var connection = await ConnectAsync();
        Assert.Equal(
            (HttpStatusCode.Conflict, "integration.no_address"), (await TestAsync(connection)).Refusal);
        await ListenAsync(connection, OrderSent);
        await TestAsync(connection, HttpStatusCode.Created);

        await RevokeAsync(connection);
        await DeliverAsync();
        await SendOrderAsync(LineOf(4));
        await DeliverAsync();

        Assert.Empty(Receiver.Messages);
        var failed = await OnlyDeliveryAsync();
        Assert.Equal(("Failed", "ConnectorEnded"), (TextOf(failed, "state"), TextOf(failed, "error")));
        Assert.Equal((HttpStatusCode.Conflict, "integration.revoked"), (await ReplayAsync(failed)).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "integration.revoked"), (await TestAsync(connection)).Refusal);
    }

    [Fact]
    public async Task AConnectionWhoseTimeIsOverIsToldNothingMore()
    {
        var connection = await ConnectAsync();
        await ListenAsync(connection, OrderSent);
        Receiver.Answer = (HttpStatusCode.InternalServerError, "broken");
        await TestAsync(connection, HttpStatusCode.Created);
        await DeliverAsync();
        await SendOrderAsync(LineOf(4));
        Assert.Single(Receiver.Messages);

        // One message waits for its next try and one for its first when the time ends.
        await Organization.ExecuteAsync(
            "UPDATE org.connectors SET valid_until = $2 WHERE tenant_id = $1", Organization.Id,
            Api.Clock.GetUtcNow() + TimeSpan.FromMinutes(1));
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await SweepAsync();
        await DeliverAsync();
        await SweepAsync();
        await DeliverAsync();

        Assert.Single(Receiver.Messages);
        var ended = ItemsOf(await Admin.ReadAsync(Deliveries));
        Assert.Equal(2, ended.Count);
        Assert.All(ended, row =>
        {
            Assert.Equal(("Failed", "ConnectorEnded"), (TextOf(row, "state"), TextOf(row, "error")));
            Assert.Equal(JsonValueKind.Null, row.GetProperty("nextTryAt").ValueKind);
        });
        Assert.Equal((HttpStatusCode.Conflict, "integration.expired"), (await TestAsync(connection)).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "integration.expired"), (await ReplayAsync(ended[0])).Refusal);

        await SendOrderAsync(LineOf(4));
        Assert.Equal(2, ItemsOf(await Admin.ReadAsync(Deliveries)).Count);
    }

    [Fact]
    public async Task ACancelledOrderIsToldAsItWasSentAndNotAsItWasRevised()
    {
        await ListenAsync(await ConnectAsync(), "OrderCancelled");
        var order = await SendOrderAsync(LineOf(4));
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "revise"));
        await SucceedAsync(Buyer.Client.PutAsync($"{Orders}/{order}", new
        {
            version = await VersionOfAsync("purchase_orders", order),
            currency = "EUR",
            deliveryAddress = "Gate 2",
            invoiceAddress = "Office 1",
            lines = new[] { LineOf(9) },
        }));

        await SucceedAsync(MoveOrderAsync(Admin, order, "cancel", "Not needed"));
        await DeliverAsync();

        var told = JsonDocument.Parse(Assert.Single(Receiver.Messages).Text).RootElement.GetProperty("order");
        Assert.Equal(1, told.GetProperty("version").GetInt32());
        var line = Assert.Single(told.GetProperty("lines").EnumerateArray());
        Assert.Equal(4m, line.GetProperty("quantity").GetDecimal());
    }

    [Fact]
    public async Task AnOrderThatWasNeverSentIsToldToNobody()
    {
        await ListenAsync(await ConnectAsync(), "OrderSent", "OrderCancelled");
        var order = await DraftOrderAsync(LineOf(4));

        await SucceedAsync(MoveOrderAsync(Admin, order, "cancel", "Not needed"));
        await DeliverAsync();

        Assert.Empty(Receiver.Messages);
        Assert.Empty(ItemsOf(await Admin.ReadAsync(Deliveries)));
    }

    [Fact]
    public async Task ASlowReceiverHoldsUpNeitherOtherOrganizationsNorTheEventsInside()
    {
        const string Slow = "/slow";
        var connection = await ConnectAsync();
        await SucceedAsync(ChangeWebhookAsync(connection.Id, $"https://erp.example.test{Slow}", OrderSent));
        await TestAsync(connection, HttpStatusCode.Created);
        await TestAsync(connection, HttpStatusCode.Created);
        var (stranger, other) = await StrangerWithSiteAsync();
        await TestOfStrangerAsync(stranger, other);
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET available_at = occurred_at WHERE type = $1 AND processed_at IS NULL",
            WebhookDelivery.RequestedEvent);
        var inside = Guid.CreateVersion7();
        await Organization.ExecuteAsync(
            "INSERT INTO platform.outbox (id, tenant_id, type, payload, deduplication_key, occurred_at, available_at, "
            + "attempts) VALUES ($1, $2, $3, '{}', $4, $5, $5, 0)",
            inside, Organization.Id, InsideConsumer.Type, $"{inside}", Api.Clock.GetUtcNow());
        Receiver.SlowPath = Slow;
        await using var worker = CreateWorker(isFake: true);
        var processor = worker.GetRequiredService<OutboxProcessor>();

        var sending = processor.ProcessWebhookAsync(Token);
        await Receiver.Arrived.Task.WaitAsync(Patience, Token);

        // The second message to the slow system waits, and the one of the other organization is taken.
        Assert.Equal(1, await processor.ProcessWebhookAsync(Token).WaitAsync(Patience, Token));
        Assert.Equal(["/slow", "/hooks"], Receiver.Messages.Select(message => message.Address.AbsolutePath));
        Assert.Equal("Sent", TextOf(Assert.Single(ItemsOf(await stranger.ReadAsync(Deliveries))), "state"));
        Assert.Equal(0, await processor.ProcessWebhookAsync(Token).WaitAsync(Patience, Token));
        while (await processor.ProcessBatchAsync(Token).WaitAsync(Patience, Token) > 0)
        {
        }

        Assert.Equal(true, await Organization.ExecuteAsync(
            "SELECT processed_at IS NOT NULL FROM platform.outbox WHERE id = $1", inside));

        Receiver.Release.SetResult();
        Assert.Equal(1, await sending);
        await DeliverAsync();

        // Each message left once.
        Assert.Equal(3, Receiver.Messages.Count);
        Assert.Equal(3, Receiver.Messages.Select(message => message.Headers["X-ProteoFM-Delivery"]).Distinct().Count());
        Assert.All(ItemsOf(await Admin.ReadAsync(Deliveries)), row => Assert.Equal("Sent", TextOf(row, "state")));
    }

    [Fact]
    public async Task AMessageOnItsWayCanBeReadAndIsNotRepeated()
    {
        const string Slow = "/slow";
        var connection = await ConnectAsync();
        await SucceedAsync(ChangeWebhookAsync(connection.Id, $"https://erp.example.test{Slow}", OrderSent));
        await TestAsync(connection, HttpStatusCode.Created);
        var waiting = await OnlyDeliveryAsync();
        Receiver.SlowPath = Slow;
        var sending = DeliverAsync();
        await Receiver.Arrived.Task.WaitAsync(Patience, Token);

        var read = await Admin.ReadAsync($"{Deliveries}/{IdOf(waiting)}").WaitAsync(Patience, Token);
        var refused = await ReplayAsync(waiting).WaitAsync(Patience, Token);

        Assert.Equal(IdOf(waiting), IdOf(read.GetProperty("item")));
        Assert.Equal((HttpStatusCode.Conflict, "integration.not_failed"), refused.Refusal);
        Receiver.Release.SetResult();
        await sending;
        Assert.Single(Receiver.Messages);
        Assert.Equal("Sent", TextOf(await OnlyDeliveryAsync(), "state"));
    }

    private async Task TestOfStrangerAsync(OrganizationClient stranger, TestOrganization other)
    {
        var issued = await SucceedAsync(
            stranger.PostAsync(Connectors, ConnectorOf("erp", EveryScope, other.FacilityId)), HttpStatusCode.Created);
        var connector = issued.Body.GetProperty("connector");
        await SucceedAsync(stranger.PutAsync($"{Connectors}/{IdOf(connector)}/webhook", new
        {
            version = connector.GetProperty("version").GetInt32(),
            address = Address,
            events = OrderSent,
            newSecret = false,
        }));
        await SucceedAsync(
            stranger.PostAsync("integrations/test", new { connectorId = IdOf(connector) }), HttpStatusCode.Created);
    }

    private Task<Answer> ReplayAsync(JsonElement delivery) => Admin.PostAsync(
        $"{Deliveries}/{IdOf(delivery)}/replay", new { version = delivery.GetProperty("version").GetInt32() });

    private Task<Answer> TestAsync(Connection connection) =>
        Admin.PostAsync("integrations/test", new { connectorId = connection.Id });

    private Task<Answer> TestAsync(Connection connection, HttpStatusCode expected) =>
        SucceedAsync(TestAsync(connection), expected);

    private async Task<JsonElement> OnlyDeliveryAsync() => Assert.Single(ItemsOf(await Admin.ReadAsync(Deliveries)));

    /// <summary>Read from the database, because a session does not last as long as the waits.</summary>
    private async Task<DateTimeOffset?> NextTryAsync() => await Organization.ExecuteAsync(
        "SELECT next_try_at FROM org.deliveries WHERE tenant_id = $1", Organization.Id) is DateTime time
        ? new DateTimeOffset(time, TimeSpan.Zero)
        : null;
}
