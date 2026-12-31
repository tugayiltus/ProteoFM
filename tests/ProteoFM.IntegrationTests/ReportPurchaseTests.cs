using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about orders and offers.</summary>
public sealed class ReportPurchaseTests(DatabaseFixture database) : PurchaseTestBase(database)
{
    [Fact]
    public async Task R39IsWhatIsStillMissing()
    {
        var order = await SendOrderAsync(LineOf(10));
        await SucceedAsync(ReceiveAsync(order, 4));

        Assert.Equal(6, (await Admin.ReportAsync("R39")).Value);
    }

    [Fact]
    public async Task R40IsTheTimeFromTheApprovalToTheFirstDelivery()
    {
        var order = await SendOrderAsync(LineOf(10));
        await GoToAsync(Api.Clock.GetUtcNow().AddDays(2));
        await SucceedAsync(ReceiveAsync(order, 4));
        await GoToAsync(Api.Clock.GetUtcNow().AddDays(3));
        await SucceedAsync(ReceiveAsync(order, 6));

        var (value, _, orders) = (await Admin.ReportAsync("R40")).Share;

        Assert.Equal((2m, 1m), (Math.Round(value!.Value, 2), orders!.Value));
    }

    [Fact]
    public async Task R41ComparesOffersOfOneCurrencyOnly()
    {
        await AddOfferAsync(Supplier, PriceOf(5, vendorCode: "A-1"));
        await AddOfferAsync(await AddSupplierAsync("Beta", "V-2"), PriceOf(7, vendorCode: "B-1"));
        await AddOfferAsync(await AddSupplierAsync("Gamma", "V-3"), PriceOf(90, vendorCode: "C-1"), "TRY");

        var report = await Admin.ReportAsync("R41");

        Assert.Equal((2m, "EUR"), (report.Value!.Value, report.Unit));
    }
}
