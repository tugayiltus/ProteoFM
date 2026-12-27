using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A10 and U18: what is missing is asked for once, in the queue that belongs to it.</summary>
public sealed class PurchaseRequestTests(DatabaseFixture database) : PurchaseTestBase(database)
{
    private static readonly (HttpStatusCode, string) Asked = (HttpStatusCode.Conflict, "purchase.already_requested");

    [Fact]
    public async Task ATechnicianRequestsButPublishesNoOrder()
    {
        var request = await SucceedAsync(RequestPartAsync(Technician, 2), HttpStatusCode.Created);
        Assert.Equal("Open", TextOf(request.Body, "state"));
        var order = await DraftOrderAsync(LineOf(2, request: request.Id));

        Assert.Equal(Forbidden, (await AskForOrderAsync(Technician, LineOf(2))).Refusal);
        foreach (var step in new[] { "submit", "approve", "send" })
        {
            Assert.Equal(NotFound, (await MoveOrderAsync(Technician, order, step)).Refusal);
        }

        Assert.Equal("Draft", await StateOfAsync(order));

        // The purchaser sends nothing without the approval either: the three rights are separate.
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "submit"));
        Assert.Equal(Forbidden, (await MoveOrderAsync(Buyer.Client, order, "approve")).Refusal);
        Assert.Equal(WrongStatus, (await MoveOrderAsync(Buyer.Client, order, "send")).Refusal);
    }

    [Fact]
    public async Task APurchaserSeesOnlyTheOwnQueue()
    {
        var second = await SignInAsync("second", Role.Purchaser);
        var free = await SignInAsync("free", Role.Purchaser);
        var goods = await AddCategoryAsync("Raw material");
        var maintenance = await AddQueueAsync("Maintenance", Category, Buyer);
        var production = await AddQueueAsync("Production", goods, second);
        var ofMaintenance = await SucceedAsync(RequestPartAsync(Technician, 2, category: Category), HttpStatusCode.Created);
        var ofProduction = await SucceedAsync(RequestPartAsync(Technician, 2, category: goods), HttpStatusCode.Created);
        var ofNobody = await SucceedAsync(RequestPartAsync(Technician, 2), HttpStatusCode.Created);

        Assert.Equal(maintenance, IdOf(ofMaintenance.Body.GetProperty("queue")));
        Assert.Equal(production, IdOf(ofProduction.Body.GetProperty("queue")));
        Assert.Equal([ofMaintenance.Id], await SeenAsync(Buyer));
        Assert.Equal([ofProduction.Id], await SeenAsync(second));
        Assert.Equal([ofNobody.Id], await SeenAsync(free));
        Assert.Equal(3, ItemsOf(await Admin.ReadAsync(Requests)).Count);
        Assert.Equal(3, ItemsOf(await Technician.ReadAsync(Requests)).Count);

        // Nobody orders for another queue, and an order follows its request.
        Assert.Equal(["lines[0].requestId"], (await AskForOrderAsync(
            second.Client, LineOf(2, request: ofMaintenance.Id))).Fields);
        var order = await DraftOrderAsync(LineOf(2, request: ofMaintenance.Id));
        Assert.Equal(NotFound, (await second.Client.GetAsync($"{Orders}/{order}")).Refusal);
        Assert.Empty(ItemsOf(await second.Client.ReadAsync(Orders)));
        Assert.Equal(NotFound, (await MoveOrderAsync(second.Client, order, "submit")).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "purchase.category_taken"),
            (await AskForQueueAsync(Admin, "General", Category, second)).Refusal);
        Assert.Equal(Forbidden, (await AskForQueueAsync(Buyer.Client, "General", goods, second)).Refusal);

        async Task<IEnumerable<Guid>> SeenAsync(Person person) =>
            ItemsOf(await person.Client.ReadAsync(Requests)).Select(row => IdOf(row));
    }

    /// <summary>A10-T: work that needs five gets five, however the requests are split, and also after the delivery.</summary>
    [Fact]
    public async Task TheSameShortageIsNotBoughtTwice()
    {
        var work = await NeedAsync(5);
        await AddOfferAsync(Supplier, PriceOf(5, vendorCode: "A-1"));
        var need = await ReadNeedAsync(work);
        Assert.Equal((5m, 0m, 5m), (NumberOf(need, "needed"), NumberOf(need, "covered"), NumberOf(need, "missing")));
        Assert.Equal(Supplier, IdOf(need.GetProperty("proposedVendor")));

        Assert.Equal(Asked, (await RequestPartAsync(Admin, 6, work)).Refusal);
        var first = await SucceedAsync(RequestPartAsync(Admin, 3, work), HttpStatusCode.Created);
        Assert.Equal(Supplier, IdOf(first.Body.GetProperty("vendor")));
        Assert.Equal(Asked, (await RequestPartAsync(Admin, 3, work)).Refusal);
        var second = await SucceedAsync(RequestPartAsync(Admin, 2, work), HttpStatusCode.Created);
        await AssertNothingMissesAsync(requested: 5);

        // The orders take the place of the requests, and the goods the place of the orders.
        var order = await SendOrderAsync(LineOf(3, request: first.Id));
        await SendOrderAsync(LineOf(2, request: second.Id));
        await AssertNothingMissesAsync(requested: 5);
        await SucceedAsync(ReceiveAsync(order, 3));
        await AssertNothingMissesAsync(requested: 2);

        async Task AssertNothingMissesAsync(decimal requested)
        {
            var now = await ReadNeedAsync(work);
            Assert.Equal((requested, 0m), (NumberOf(now, "requested"), NumberOf(now, "missing")));
            Assert.Equal(Asked, (await RequestPartAsync(Admin, 1, work)).Refusal);
        }
    }

    [Fact]
    public async Task TwoRequestsAtTheSameMomentBuyOnce()
    {
        var work = await NeedAsync(5);

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.work_orders WHERE id = $1 FOR UPDATE", work);
        var answers = Task.WhenAll(RequestPartAsync(Admin, 5, work), RequestPartAsync(Admin, 5, work));
        await held.CommitWhenBlockedAsync();

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.Conflict], (await answers).Select(answer => answer.Status).Order());
        Assert.Equal(Asked, Assert.Single(await answers, answer => answer.Status == HttpStatusCode.Conflict).Refusal);
        Assert.Single(ItemsOf(await Admin.ReadAsync(Requests)));
    }

    /// <summary>One order buys for a request. The request comes back when the order ends without goods.</summary>
    [Fact]
    public async Task OneOrderTakesARequest()
    {
        var request = (await SucceedAsync(RequestPartAsync(Technician, 2), HttpStatusCode.Created)).Id;
        Assert.Equal(
            ["lines[0].requestId"], (await AskForOrderAsync(Buyer.Client, LineOf(1, request: request))).Fields);
        var order = await DraftOrderAsync(LineOf(2, request: request));

        Assert.Equal(
            (HttpStatusCode.Conflict, "purchase.request_taken"),
            (await AskForOrderAsync(Buyer.Client, LineOf(2, request: request))).Refusal);
        var taken = await ReadRequestAsync(request);
        Assert.Equal(("Ordered", order), (TextOf(taken, "state"), IdOf(taken, "orderId")));
        Assert.Equal(WrongStatus, (await CancelAsync(Technician)).Refusal);

        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "cancel", "Found another vendor."));
        Assert.Equal("Open", TextOf(await ReadRequestAsync(request), "state"));
        await SucceedAsync(CancelAsync(Technician));
        Assert.Equal("Cancelled", TextOf(await ReadRequestAsync(request), "state"));

        async Task<Answer> CancelAsync(OrganizationClient person) => await person.PostAsync(
            $"{Requests}/{request}/cancel",
            new { version = await VersionOfAsync("purchase_requests", request), reason = "Not needed." });
    }

    /// <summary>
    /// The part of hidden work is still bought, but its request names neither the work nor what was written about it.
    /// </summary>
    [Fact]
    public async Task ARequestNeverTellsOfHiddenSensitiveWork()
    {
        var category = await AddCategoryAsync("Private");
        var work = await CreateWorkOfAsync(category);
        await SucceedAsync(Admin.PutAsync($"work-orders/{work}/parts/{Part}", new { quantity = 2, version = 0 }));
        var request = (await SucceedAsync(
            Admin.PostAsync(Requests, new
            {
                facilityId = Organization.FacilityId,
                partId = Part,
                quantity = 2,
                workOrderId = work,
                note = "For the safe.",
            }),
            HttpStatusCode.Created)).Id;
        foreach (var person in new[] { Admin, Buyer.Client })
        {
            Assert.Equal("For the safe.", TextOf(Assert.Single(ItemsOf(await person.ReadAsync(Requests))), "note"));
        }

        var handler = await SignInAsync("handler", Role.Technician);
        await SucceedAsync(MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member)));

        foreach (var person in new[] { Admin, Buyer.Client })
        {
            var row = Assert.Single(ItemsOf(await person.ReadAsync(Requests)));
            Assert.Equal(request, IdOf(row));
            Assert.Equal(2, row.GetProperty("quantity").GetDecimal());
            foreach (var name in new[] { "workOrderId", "workOrderNumber", "note", "cancelReason" })
            {
                Assert.Equal(JsonValueKind.Null, row.GetProperty(name).ValueKind);
            }

            Assert.Empty(ItemsOf(await person.ReadAsync($"{Requests}?workOrderId={work}")));
        }

        Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{work}/purchase-needs")).Refusal);
    }

    /// <summary>A new piece of work that needs the part.</summary>
    private async Task<Guid> NeedAsync(decimal quantity)
    {
        var work = await CreateWorkOfAsync(Category);
        await SucceedAsync(Admin.PutAsync($"work-orders/{work}/parts/{Part}", new { quantity, version = 0 }));
        return work;
    }

    private async Task<JsonElement> ReadNeedAsync(Guid work) =>
        Assert.Single((await Admin.ReadAsync($"work-orders/{work}/purchase-needs")).EnumerateArray());

    private async Task<Guid> AddQueueAsync(string kind, Guid category, Person purchaser) =>
        (await SucceedAsync(AskForQueueAsync(Admin, kind, category, purchaser), HttpStatusCode.Created)).Id;

    private Task<Answer> AskForQueueAsync(OrganizationClient person, string kind, Guid category, Person purchaser) =>
        person.PostAsync("purchase-queues", new
        {
            facilityId = Organization.FacilityId,
            kind,
            name = $"{kind} purchases",
            categoryIds = new[] { category },
            memberIds = new[] { purchaser.Member },
        });
}
