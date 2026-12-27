using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S3-T and E12-T: goods arrive for the approved version of an order, and each delivery is booked once.</summary>
public sealed class PurchaseReceiptTests(DatabaseFixture database) : PurchaseTestBase(database)
{
    private static readonly (HttpStatusCode, string) TooMany = (HttpStatusCode.Conflict, "purchase.more_than_ordered");
    private static readonly (HttpStatusCode, string) TooManyBack = (HttpStatusCode.Conflict, "purchase.more_than_received");

    [Fact]
    public async Task FourAndSixFillAnOrderOfTen()
    {
        var order = await SendOrderAsync(LineOf(10));

        var first = await SucceedAsync(ReceiveAsync(order, 4));
        Assert.Equal("PartlyReceived", TextOf(first.Body.GetProperty("order"), "state"));
        Assert.Equal(4m, await StockAsync());

        var second = await SucceedAsync(ReceiveAsync(order, 6));
        Assert.Equal("Received", TextOf(second.Body.GetProperty("order"), "state"));
        Assert.Equal((10m, 2L), (await StockAsync(), await MovementsAsync()));
        Assert.Equal(10m, NumberOf(RowsOf(RowsOf(second.Body, "versions")[0], "lines")[0], "received"));
        Assert.Equal([1, 1], RowsOf(second.Body, "receipts").Select(row => row.GetProperty("orderVersion").GetInt32()));

        // A full order takes nothing more, and there is no rest to cancel.
        Assert.Equal(WrongStatus, (await ReceiveAsync(order, 1)).Refusal);
        Assert.Equal(WrongStatus, (await MoveOrderAsync(Buyer.Client, order, "cancel", "Too late.")).Refusal);
    }

    /// <summary>S3-T: the same delivery again leaves four, with the same key and also with another one.</summary>
    [Fact]
    public async Task ARepeatedReceiptBooksOnce()
    {
        var order = await SendOrderAsync(LineOf(10));
        var delivery = await DeliveryOfAsync(order, 4);
        var key = Guid.NewGuid().ToString();

        await SucceedAsync(Admin.PostAsync($"{Orders}/{order}/receive", delivery, key));

        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"),
            (await Admin.PostAsync($"{Orders}/{order}/receive", delivery, key)).Refusal);
        Assert.Equal(Outdated, (await Admin.PostAsync($"{Orders}/{order}/receive", delivery)).Refusal);
        Assert.Equal((4m, 1L), (await StockAsync(), await MovementsAsync()));
        Assert.Single(RowsOf(await ReadOrderAsync(order), "receipts"));
    }

    [Fact]
    public async Task TwoReceiptsAtTheSameMomentBookOnce()
    {
        var order = await SendOrderAsync(LineOf(10));
        var delivery = await DeliveryOfAsync(order, 4);

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.purchase_orders WHERE id = $1 FOR UPDATE", order);
        var answers = Task.WhenAll(
            Admin.PostAsync($"{Orders}/{order}/receive", delivery), Admin.PostAsync($"{Orders}/{order}/receive", delivery));
        await held.CommitWhenBlockedAsync();

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict], (await answers).Select(answer => answer.Status).Order());
        Assert.Equal((4m, 1L), (await StockAsync(), await MovementsAsync()));
    }

    [Fact]
    public async Task MoreThanOrderedIsRefused()
    {
        var order = await SendOrderAsync(LineOf(10));

        Assert.Equal(TooMany, (await ReceiveAsync(order, 11)).Refusal);
        await SucceedAsync(ReceiveAsync(order, 4));
        Assert.Equal(TooMany, (await ReceiveAsync(order, 7)).Refusal);

        Assert.Equal((4m, 1L), (await StockAsync(), await MovementsAsync()));
        Assert.Equal("PartlyReceived", await StateOfAsync(order));
    }

    [Fact]
    public async Task TheRestIsCancelledForAReason()
    {
        var order = await SendOrderAsync(LineOf(10));
        await SucceedAsync(ReceiveAsync(order, 4));

        Assert.Equal(["reason"], (await MoveOrderAsync(Buyer.Client, order, "cancel", " ")).Fields);
        var closed = await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "cancel", "Sold out."));

        Assert.Equal("Closed", TextOf(closed.Body.GetProperty("order"), "state"));
        Assert.Equal("Sold out.", TextOf(closed.Body, "closeReason"));
        Assert.Equal(WrongStatus, (await ReceiveAsync(order, 6)).Refusal);
        Assert.Equal(4m, await StockAsync());
    }

    /// <summary>E12-T: what was delivered for the first version is refused once a second one was sent.</summary>
    [Fact]
    public async Task AnOldVersionReceivesNothing()
    {
        var order = await SendOrderAsync(LineOf(10));
        var old = await ReadOrderAsync(order);
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "revise"));

        // While the second version is written, neither of the two receives anything.
        foreach (var version in new[] { 1, 2 })
        {
            Assert.Equal(
                (HttpStatusCode.Conflict, "purchase.outdated_version"), (await ReceiveAsync(order, 1, version)).Refusal);
        }

        await SendAsync(order);
        var record = await VersionOfAsync("purchase_orders", order);
        var line = IdOf(RowsOf(RowsOf(old, "versions")[0], "lines")[0]);
        Assert.Equal(
            (HttpStatusCode.Conflict, "purchase.outdated_version"), (await ReceiveLineAsync(orderVersion: 1)).Refusal);
        Assert.Equal(["lines[0].orderLineId"], (await ReceiveLineAsync(orderVersion: 2)).Fields);
        Assert.Equal((0m, 0L), (await StockAsync(), await MovementsAsync()));
        await SucceedAsync(ReceiveAsync(order, 10));

        Task<Answer> ReceiveLineAsync(int orderVersion) => Admin.PostAsync($"{Orders}/{order}/receive", new
        {
            orderVersion,
            version = record,
            lines = new[] { new { orderLineId = line, binId = Shelf, quantity = 1 } },
        });
    }

    [Fact]
    public async Task GoodsThatGoBackOpenTheOrderAgain()
    {
        var order = await SendOrderAsync(LineOf(10));
        await SucceedAsync(ReceiveAsync(order, 10));

        Assert.Equal(["reason"], (await ReturnAsync(order, 3, " ")).Fields);
        Assert.Equal(TooManyBack, (await ReturnAsync(order, 11)).Refusal);
        var returned = await SucceedAsync(ReturnAsync(order, 3));

        Assert.Equal("PartlyReceived", TextOf(returned.Body.GetProperty("order"), "state"));
        Assert.Equal((7m, 2L), (await StockAsync(), await MovementsAsync()));
        Assert.Equal(TooManyBack, (await ReturnAsync(order, 8)).Refusal);
        Assert.Equal(TooMany, (await ReceiveAsync(order, 4)).Refusal);
        await SucceedAsync(ReceiveAsync(order, 3));
        Assert.Equal((10m, "Received"), (await StockAsync(), await StateOfAsync(order)));
        Assert.Contains(
            ItemsOf(await Admin.ReadAsync($"stock/movements?partId={Part}")), row => TextOf(row, "kind") == "SupplierReturn");
    }

    /// <summary>A receipt that was a mistake is taken back as a whole and once.</summary>
    [Fact]
    public async Task AReceiptIsReversedOnce()
    {
        var order = await SendOrderAsync(LineOf(10));
        await SucceedAsync(ReceiveAsync(order, 4));

        var reversed = await SucceedAsync(ReverseAsync(order));

        Assert.Equal("Sent", TextOf(reversed.Body.GetProperty("order"), "state"));
        Assert.Equal((0m, 2L), (await StockAsync(), await MovementsAsync()));
        Assert.Equal(TooManyBack, (await ReverseAsync(order)).Refusal);
        await SucceedAsync(ReceiveAsync(order, 10));
        await SucceedAsync(ReturnAsync(order, 1, receipt: 0));
        Assert.Equal(TooManyBack, (await ReverseAsync(order, receipt: 0)).Refusal);
        Assert.Equal((9m, 4L), (await StockAsync(), await MovementsAsync()));
    }

    /// <summary>Whoever keeps the store receives what was sent. A purchaser does not receive the own order.</summary>
    [Fact]
    public async Task TheStoreReceivesAndThePurchaserDoesNot()
    {
        var keeper = await SignInAsync("keeper", Role.StoreKeeper);
        var draft = await DraftOrderAsync(LineOf(10));
        Assert.Equal(NotFound, (await keeper.Client.GetAsync($"{Orders}/{draft}")).Refusal);
        await SendAsync(draft);

        Assert.Equal(Forbidden, (await Buyer.Client.PostAsync(
            $"{Orders}/{draft}/receive", await DeliveryOfAsync(draft, 4))).Refusal);
        await SucceedAsync(keeper.Client.PostAsync($"{Orders}/{draft}/receive", await DeliveryOfAsync(draft, 4)));
        Assert.Equal(Forbidden, (await MoveOrderAsync(keeper.Client, draft, "cancel", "Not mine.")).Refusal);
        Assert.Equal(4m, await StockAsync());
    }

    /// <summary>The figures of a vendor: goods that came less goods that went back, without tax, at the sites of the reader.</summary>
    [Fact]
    public async Task TheSpendingCountsWhatStayed()
    {
        var order = await SendOrderAsync(LineOf(10));
        Assert.Empty(await SpendingAsync(Admin));
        await SucceedAsync(ReceiveAsync(order, 10));
        await SucceedAsync(ReturnAsync(order, 4));

        var amount = Assert.Single(await SpendingAsync(Admin));
        Assert.Equal(("EUR", 30m), (TextOf(amount, "currency"), NumberOf(amount, "amount")));

        var elsewhere = await Admin.AddFacilityAsync("SOUTH");
        await SucceedAsync(Admin.PutAsync($"vendors/{Supplier}", new
        {
            values = VendorOf("Alpha", new
            {
                kind = "Supplier",
                externalCode = "V-1",
                facilityIds = new[] { Organization.FacilityId, elsewhere },
            }),
            version = await VersionOfAsync("vendors", Supplier),
        }));
        var other = await SignInAsync("other", Role.Requester);
        await Organization.GrantAsync(other.Member, elsewhere, Role.FacilityAdmin);
        Assert.Empty(await SpendingAsync(other.Client));
    }

    private async Task<IReadOnlyList<JsonElement>> SpendingAsync(OrganizationClient person) =>
        RowsOf(await person.ReadAsync($"vendors/{Supplier}/overview"), "spending");

    /// <summary>The receipts are read with the newest one first.</summary>
    private async Task<Answer> ReturnAsync(Guid order, decimal quantity, string reason = "Damaged.", int? receipt = null)
    {
        var read = await ReadOrderAsync(order);
        var source = ReceiptOf(read, receipt);
        return await Admin.PostAsync($"purchase-receipts/{IdOf(source)}/return", new
        {
            version = read.GetProperty("order").GetProperty("version").GetInt32(),
            reason,
            lines = new[] { new { receiptLineId = IdOf(RowsOf(source, "lines")[0]), quantity } },
        });
    }

    private async Task<Answer> ReverseAsync(Guid order, int? receipt = null)
    {
        var read = await ReadOrderAsync(order);
        return await Admin.PostAsync($"purchase-receipts/{IdOf(ReceiptOf(read, receipt))}/reverse", new
        {
            version = read.GetProperty("order").GetProperty("version").GetInt32(),
            reason = "Wrong order.",
        });
    }

    private static JsonElement ReceiptOf(JsonElement order, int? index)
    {
        var receipts = RowsOf(order, "receipts").Where(row => TextOf(row, "kind") == "Receipt").ToList();
        return index is { } wanted ? receipts[wanted] : receipts[^1];
    }
}
