using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about the stock.</summary>
public sealed class ReportStockTests(DatabaseFixture database) : StockTestBase(database)
{
    [Fact]
    public async Task R34AndR35KnowWhatLiesInTheStores()
    {
        var store = await AddWarehouseAsync("MAIN");
        var (first, second) = (await AddBinAsync(store, "A-1"), await AddBinAsync(store, "A-2"));
        var low = await AddPartAsync("LOW", new { minimumStock = 20 });
        var enough = await AddPartAsync("ENOUGH", new { minimumStock = 3 });
        await ReceiveAsync(low, first, 10);
        await ReceiveAsync(low, second, 5);
        await ReceiveAsync(enough, first, 4);

        Assert.Equal(19, (await Admin.ReportAsync("R34")).Value);
        Assert.Equal(["LOW Part LOW"], (await Admin.ReportAsync("R35")).Names);
    }

    [Fact]
    public async Task R36CountsTheDaysSinceSomethingMoved()
    {
        var part = await AddPartAsync("OLD");
        await ReceiveAsync(part, await AddBinAsync(await AddWarehouseAsync("MAIN"), "A-1"), 1);
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE tenant_id = $1", Organization.Id);

        Api.Clock.Advance(TimeSpan.FromDays(10));
        Admin = new OrganizationClient(await Api.SignInAsync(Organization), Organization);

        Assert.Equal(10, (await Admin.ReportAsync("R36")).Value);
    }

    [Fact]
    public async Task R38IsWhatACountFound()
    {
        var part = await AddPartAsync("CNT");
        var shelf = await AddBinAsync(await AddWarehouseAsync("MAIN"), "A-1");
        await ReceiveAsync(part, shelf, 10);
        Assert.Equal(
            HttpStatusCode.OK,
            (await Admin.PostAsync(
                "stock/count", new { partId = part, binId = shelf, counted = 8, reason = "Two were broken." })).Status);

        Assert.Equal(-2, (await Admin.ReportAsync("R38")).Value);
    }
}
