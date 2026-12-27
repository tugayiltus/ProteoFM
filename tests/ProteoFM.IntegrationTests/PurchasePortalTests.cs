using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>S3: a vendor follows its own orders, says yes, ships and sees what arrived.</summary>
public sealed class PurchasePortalTests(DatabaseFixture database) : PurchaseTestBase(database)
{
    private const string PortalOrders = "vendor-portal/orders";

    [Fact]
    public async Task AVendorFollowsItsOrder()
    {
        var vendor = await OpenPortalAsync(Supplier, "seller", opensOrders: true);
        var order = await DraftOrderAsync(LineOf(10));
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "submit"));
        await SucceedAsync(MoveOrderAsync(Admin, order, "approve"));
        Assert.Empty(ItemsOf(await vendor.ReadAsync(PortalOrders)));
        Assert.Equal(NotFound, (await vendor.GetAsync($"{PortalOrders}/{order}")).Refusal);

        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "send"));
        Assert.Equal(order, IdOf(Assert.Single(ItemsOf(await vendor.ReadAsync(PortalOrders)))));
        Assert.Equal(WrongStatus, (await AnswerAsync(vendor, order, "Shipped", Text(Today.AddDays(2)))).Refusal);
        await SucceedAsync(AnswerAsync(vendor, order, "Accepted"));
        await SucceedAsync(AnswerAsync(vendor, order, "Shipped", Text(Today.AddDays(2))));
        await SucceedAsync(ReceiveAsync(order, 4));

        var seen = await vendor.ReadAsync($"{PortalOrders}/{order}");
        Assert.Equal("PartlyReceived", TextOf(seen, "state"));
        var line = Assert.Single(RowsOf(seen, "lines"));
        Assert.Equal((10m, 4m, 50m), (NumberOf(line, "quantity"), NumberOf(line, "received"), NumberOf(line, "net")));
        Assert.Equal(["Accepted", "Shipped"], RowsOf(seen, "updates").Select(row => TextOf(row, "kind")).Order());
        Assert.Equal(2, RowsOf(await ReadOrderAsync(order), "updates").Count);
    }

    /// <summary>What the organization writes for itself, and who works there, does not reach the vendor.</summary>
    [Fact]
    public async Task AVendorSeesNothingOfTheInside()
    {
        var vendor = await OpenPortalAsync(Supplier, "seller", opensOrders: true);
        var order = await SendOrderAsync(LineOf(10));
        await SucceedAsync(Buyer.Client.PostAsync($"{Orders}/{order}/vendor-answer", new
        {
            version = await VersionOfAsync("purchase_orders", order),
            kind = "Accepted",
            text = "INTERNAL said it by phone",
        }));

        var seen = await vendor.ReadAsync($"{PortalOrders}/{order}");

        Assert.Equal("Accepted", TextOf(seen, "state"));
        Assert.Empty(RowsOf(seen, "updates"));
        Assert.DoesNotContain("INTERNAL", seen.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("buyer", seen.GetRawText(), StringComparison.OrdinalIgnoreCase);
        foreach (var path in new[]
        {
            Orders, $"{Orders}/{order}", Requests, "supplier-offers", "purchase-queues",
            $"purchase-comparisons?facilityId={Organization.FacilityId}&partId={Part}&quantity=1",
        })
        {
            Assert.NotEqual(HttpStatusCode.OK, (await vendor.GetAsync(path)).Status);
        }
    }

    /// <summary>An access without the orders, and another vendor, find nothing.</summary>
    [Fact]
    public async Task OnlyAnAccessForOrdersOpensThem()
    {
        var beta = await AddSupplierAsync("Beta", "V-2");
        var hired = await HireAsync("Gamma");
        var other = await OpenPortalAsync(beta, "other", opensOrders: true);
        var order = await SendOrderAsync(LineOf(10));

        foreach (var person in new[] { hired.Client, other })
        {
            Assert.Empty(ItemsOf(await person.ReadAsync(PortalOrders)));
            Assert.Equal(NotFound, (await person.GetAsync($"{PortalOrders}/{order}")).Refusal);
            Assert.Equal(NotFound, (await AnswerAsync(person, order, "Accepted")).Refusal);
        }

        Assert.Equal("Sent", await StateOfAsync(order));

        // Somebody who sees neither jobs nor orders would see nothing at all.
        var refused = await Admin.PostAsync($"vendors/{Supplier}/accesses", new
        {
            email = EmailOf("nothing"),
            validUntil = Api.Clock.GetUtcNow().AddDays(30),
            jobIds = Array.Empty<Guid>(),
        });
        Assert.Equal(["jobIds"], refused.Fields);
    }

    /// <summary>While an order is corrected its old version is out of sight, so nobody ships by it.</summary>
    [Fact]
    public async Task AVendorDoesNotAnswerWhileTheOrderIsCorrected()
    {
        var vendor = await OpenPortalAsync(Supplier, "seller", opensOrders: true);
        var order = await SendOrderAsync(LineOf(10));
        await SucceedAsync(AnswerAsync(vendor, order, "Declined", text: "Out of stock."));
        Assert.Equal("Declined", await StateOfAsync(order));

        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "revise"));
        Assert.Equal(NotFound, (await AnswerAsync(vendor, order, "Accepted")).Refusal);
        Assert.Empty(ItemsOf(await vendor.ReadAsync(PortalOrders)));

        await SendAsync(order);
        Assert.Equal(2, (await vendor.ReadAsync($"{PortalOrders}/{order}")).GetProperty("orderVersion").GetInt32());
        await SucceedAsync(AnswerAsync(vendor, order, "Accepted"));
    }

    private async Task<OrganizationClient> OpenPortalAsync(Guid vendor, string name, bool opensOrders) =>
        await AcceptAsync((await SucceedAsync(
            Admin.PostAsync($"vendors/{vendor}/accesses", new
            {
                email = EmailOf(name),
                validUntil = Api.Clock.GetUtcNow().AddDays(30),
                jobIds = Array.Empty<Guid>(),
                opensOrders,
            }), HttpStatusCode.Created)).Id);

    private async Task<Answer> AnswerAsync(
        OrganizationClient person, Guid order, string kind, string? expectedOn = null, string? text = null) =>
        await person.PostAsync(
            $"{PortalOrders}/{order}/updates",
            new { version = await VersionOfAsync("purchase_orders", order), kind, expectedOn, text });
}
