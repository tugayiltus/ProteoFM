using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class ReportMeterTests(DatabaseFixture database) : MeterTestBase(database)
{
    [Fact]
    public async Task R21AddsWhatEachCounterRanAlsoAfterItWasChanged()
    {
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 100, Now.AddDays(-3));
        await RecordAsync(meter, 130, Now.AddDays(-2));
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(meter, 5, at: Now.AddDays(-1))).Status);
        await RecordAsync(meter, 8);

        var report = await Planner.ReportAsync("R21");

        Assert.Equal(33, report.Value);
        Assert.Equal("h", report.Unit);
    }
}
