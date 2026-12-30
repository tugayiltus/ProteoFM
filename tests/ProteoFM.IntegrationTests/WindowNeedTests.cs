using System.Globalization;
using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class WindowNeedTests(DatabaseFixture database) : MaterialTestBase(database)
{
    private DateTimeOffset Now => Api.Clock.GetUtcNow();

    [Fact]
    public async Task TwoWorksInOneWindowMissTogetherWhatNeitherMissesAlone()
    {
        var first = await AddNeedAsync(4, Now.AddHours(2));
        var second = await AddNeedAsync(6, Now.AddHours(5));
        await PutOnShelfAsync(7);

        Assert.Equal(0, NumberOf(PartIn(await ReadMaterialsAsync(first)), "missing"));
        Assert.Equal(0, NumberOf(PartIn(await ReadMaterialsAsync(second)), "missing"));
        var need = Assert.Single(await ReadAsync());

        Assert.Equal(Part, IdOf(need, "partId"));
        Assert.Equal((10, 7, 3), (NumberOf(need, "needed"), NumberOf(need, "available"), NumberOf(need, "missing")));
        Assert.Equal([first, second], RowsOf(need, "works").Select(row => IdOf(row)));
        Assert.Equal([4, 6], RowsOf(need, "works").Select(row => NumberOf(row, "needed")));
    }

    [Fact]
    public async Task ReservedAvailableAndOrderedPartsStandApartForEachStore()
    {
        var work = await AddNeedAsync(4, Now.AddHours(2));
        await AddNeedAsync(6, Now.AddHours(5));
        await PutOnShelfAsync(7);
        await ReserveAsync(work, 3);
        await ExpectAsync(await SendOrderAsync(LineOf(5)), Today.AddDays(2));

        var need = Assert.Single(await ReadAsync());
        var store = Assert.Single(RowsOf(need, "stores"));

        Assert.Equal(Store, IdOf(store, "warehouseId"));
        Assert.Equal((3, 4), (NumberOf(store, "reserved"), NumberOf(store, "available")));
        Assert.Equal((5, 0), (NumberOf(store, "onOrder"), NumberOf(store, "overdue")));
        Assert.Equal(Text(Today.AddDays(2)), TextOf(store, "expectedOn"));

        // What is on its way is shown, but it is not there.
        Assert.Equal(3, NumberOf(need, "missing"));
    }

    [Fact]
    public async Task ALateDeliveryIsNotStock()
    {
        await AddNeedAsync(4, Now.AddHours(2));
        var order = await SendOrderAsync(LineOf(5));
        await ExpectAsync(order, Today.AddDays(-1));

        var need = Assert.Single(await ReadAsync());
        var store = Assert.Single(RowsOf(need, "stores"));

        Assert.Equal((0, 5), (NumberOf(store, "onOrder"), NumberOf(store, "overdue")));
        Assert.Equal(JsonValueKind.Null, store.GetProperty("expectedOn").ValueKind);
        Assert.Equal((0, 4), (NumberOf(need, "available"), NumberOf(need, "missing")));
    }

    [Fact]
    public async Task ADraftIsNotOnItsWay()
    {
        await AddNeedAsync(4, Now.AddHours(2));
        await DraftOrderAsync(LineOf(5));

        Assert.Empty(RowsOf(Assert.Single(await ReadAsync()), "stores"));
    }

    [Fact]
    public async Task OnlyOpenWorkOfTheWindowCounts()
    {
        await AddNeedAsync(4, Now.AddHours(2));
        await AddNeedAsync(5, Now.AddDays(3));
        var cancelled = await AddNeedAsync(6, Now.AddHours(3));
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Cancelled' WHERE tenant_id = $1 AND id = $2", Organization.Id, cancelled);

        Assert.Equal(4, NumberOf(Assert.Single(await ReadAsync()), "needed"));
        Assert.Equal(9, NumberOf(Assert.Single(await ReadAsync(days: 4)), "needed"));
    }

    [Fact]
    public async Task WhoMaySeeNoStockGetsNothing()
    {
        var guest = await SignInAsync("guest", Role.Requester);

        Assert.Equal(Forbidden, (await guest.Client.GetAsync(Path(1))).Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await Admin.GetAsync(Path(-1))).Refusal);
    }

    private async Task<Guid> AddNeedAsync(decimal quantity, DateTimeOffset dueAt)
    {
        var work = await AddWorkAsync(dueAt: dueAt);
        await SetNeedAsync(work, quantity);
        return work;
    }

    /// <summary>The purchaser writes down what the vendor said on the telephone.</summary>
    private async Task ExpectAsync(Guid order, DateOnly day) => await SucceedAsync(Buyer.Client.PostAsync(
        $"{Orders}/{order}/vendor-answer",
        new { version = await VersionOfAsync("purchase_orders", order), kind = "Accepted", expectedOn = Text(day) }));

    private async Task<List<JsonElement>> ReadAsync(int days = 1) =>
        [.. (await Admin.ReadAsync(Path(days))).EnumerateArray()];

    private string Path(int days) => string.Create(
        CultureInfo.InvariantCulture,
        $"stock/window-needs?facilityId={Organization.FacilityId}&from={Now.UtcDateTime:s}Z&until={Now.AddDays(days).UtcDateTime:s}Z");

    private static JsonElement PartIn(JsonElement materials) => Assert.Single(RowsOf(materials, "parts"));
}
