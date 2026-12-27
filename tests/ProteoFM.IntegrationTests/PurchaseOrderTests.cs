using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S3-T, E12-T and U22: an order is written, decided by somebody else, corrected and sent.</summary>
public sealed class PurchaseOrderTests(DatabaseFixture database) : PurchaseTestBase(database)
{
    private static readonly (HttpStatusCode, string) Own = (HttpStatusCode.Forbidden, "purchase.own_order");

    /// <summary>Neither the person who wrote the order nor the one who submitted it decides about it.</summary>
    [Fact]
    public async Task NobodyApprovesTheOwnOrder()
    {
        var boss = (await SignInAsync("boss", Role.FacilityAdmin)).Client;
        var own = OrderIdOf(await SucceedAsync(AskForOrderAsync(Admin, LineOf(10)), HttpStatusCode.Created));
        await SucceedAsync(MoveOrderAsync(Admin, own, "submit"));

        Assert.Equal(Own, (await MoveOrderAsync(Admin, own, "approve")).Refusal);
        Assert.Equal(Own, (await MoveOrderAsync(Admin, own, "reject", "Not mine.")).Refusal);
        Assert.Equal(Forbidden, (await MoveOrderAsync(Buyer.Client, own, "approve")).Refusal);
        await SucceedAsync(MoveOrderAsync(boss, own, "approve"));

        var submitted = await DraftOrderAsync(LineOf(10));
        await SucceedAsync(MoveOrderAsync(boss, submitted, "submit"));
        Assert.Equal(Own, (await MoveOrderAsync(boss, submitted, "approve")).Refusal);
        await SucceedAsync(MoveOrderAsync(Admin, submitted, "approve"));
        Assert.Equal(WrongStatus, (await MoveOrderAsync(Admin, submitted, "approve")).Refusal);
    }

    /// <summary>E12-T: the correction is another version. The rejected one stays as it was, with the reason.</summary>
    [Fact]
    public async Task ARejectedVersionAndItsDecisionStay()
    {
        var order = await DraftOrderAsync(LineOf(10));
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "submit"));
        Assert.Equal(["reason"], (await MoveOrderAsync(Admin, order, "reject", " ")).Fields);
        await SucceedAsync(MoveOrderAsync(Admin, order, "reject", "Too many."));
        Assert.Equal(WrongStatus, (await ChangeAsync(order, "Gate 3", LineOf(6))).Refusal);

        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "revise"));
        await SucceedAsync(ChangeAsync(order, "Gate 3", LineOf(6)));
        await SendAsync(order);

        var read = await ReadOrderAsync(order);
        Assert.Equal((2, 2), (
            read.GetProperty("order").GetProperty("currentVersion").GetInt32(), read.GetProperty("sentVersion").GetInt32()));
        var versions = RowsOf(read, "versions");
        Assert.Equal(["Approved", "Rejected"], versions.Select(version => TextOf(version, "decision")));
        Assert.Equal(["Gate 3", "Gate 2"], versions.Select(version => TextOf(version, "deliveryAddress")));
        Assert.Equal([6m, 10m], versions.Select(version => NumberOf(Assert.Single(RowsOf(version, "lines")), "quantity")));
        Assert.Equal("Too many.", TextOf(versions[1], "decisionReason"));
        Assert.NotNull(TextOf(versions[1], "decidedBy"));
    }

    /// <summary>E12-T: every line is rounded, and the totals with and without tax are the sums of the lines.</summary>
    [Fact]
    public async Task TheTotalsOfAnOrderAreTheSumOfItsLines()
    {
        var other = await AddPartAsync("LMP-1");
        var order = await DraftOrderAsync(
            new
            {
                partId = Part,
                quantity = 30,
                price = PriceOf(900, packSize: 10, discountPercent: 10, taxPercent: 20, carriage: 5.55m),
            },
            new { partId = other, quantity = 1, price = PriceOf(0.125m, taxPercent: 50) });

        var read = await ReadOrderAsync(order);

        var lines = RowsOf(RowsOf(read, "versions")[0], "lines");
        Assert.Equal(
            [(2435.55m, 487.11m, 2922.66m), (0.13m, 0.07m, 0.20m)],
            lines.Select(line => (NumberOf(line, "net"), NumberOf(line, "tax"), NumberOf(line, "gross"))));
        var totals = read.GetProperty("order").GetProperty("totals");
        Assert.Equal(
            (2435.68m, 487.18m, 2922.86m),
            (NumberOf(totals, "net"), NumberOf(totals, "tax"), NumberOf(totals, "gross")));
        Assert.Equal(["lines[0].quantity"], (await AskForOrderAsync(
            Buyer.Client, new { partId = Part, quantity = 15, price = PriceOf(900, packSize: 10) })).Fields);
    }

    /// <summary>The order copies the price that was chosen. Neither the end of the offer nor its withdrawal changes it.</summary>
    [Fact]
    public async Task TheChosenPriceStaysWithTheOrder()
    {
        var offer = await AddOfferAsync(Supplier, PriceOf(900, packSize: 10, vendorCode: "A-10"));
        var line = new { partId = Part, quantity = 10, quoteLineId = QuoteOf(offer) };
        var order = await DraftOrderAsync(line);
        await EndOfferAsync(offer);
        await SucceedAsync(Buyer.Client.PostAsync(
            $"supplier-offers/{IdOf(offer)}/withdraw", new { version = offer.GetProperty("version").GetInt32() }));

        var changed = await SucceedAsync(ChangeAsync(
            order, "Gate 2", new { partId = Part, quantity = 20, quoteLineId = QuoteOf(offer) }));

        var kept = Assert.Single(RowsOf(RowsOf(changed.Body, "versions")[0], "lines"));
        Assert.Equal((900m, 1800m), (NumberOf(kept.GetProperty("price"), "packPrice"), NumberOf(kept, "net")));
        Assert.Equal("A-10", TextOf(kept.GetProperty("price"), "vendorCode"));
        Assert.Equal(
            (HttpStatusCode.Conflict, "purchase.offer_expired"), (await AskForOrderAsync(Buyer.Client, line)).Refusal);
    }

    [Fact]
    public async Task AStepNeedsTheRightState()
    {
        var first = await DraftOrderAsync(LineOf(1));
        var second = await DraftOrderAsync(LineOf(1));

        Assert.NotEqual(await NumberAsync(first), await NumberAsync(second));
        foreach (var step in new[] { "approve", "revise", "send" })
        {
            Assert.Equal(WrongStatus, (await MoveOrderAsync(Admin, first, step)).Refusal);
        }

        Assert.Equal(Outdated, (await Buyer.Client.PostAsync($"{Orders}/{first}/submit", new { version = 9 })).Refusal);
        await SucceedAsync(MoveOrderAsync(Buyer.Client, first, "submit"));
        Assert.Equal(WrongStatus, (await MoveOrderAsync(Admin, first, "send")).Refusal);

        async Task<string?> NumberAsync(Guid order) => TextOf((await ReadOrderAsync(order)).GetProperty("order"), "number");
    }

    private async Task<Answer> ChangeAsync(Guid order, string address, params object[] lines) =>
        await Buyer.Client.PutAsync($"{Orders}/{order}", new
        {
            currency = "EUR",
            deliveryAddress = address,
            invoiceAddress = "Office 1",
            lines,
            version = await VersionOfAsync("purchase_orders", order),
        });
}
