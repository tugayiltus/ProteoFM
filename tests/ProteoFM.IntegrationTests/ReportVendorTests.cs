using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about outside companies.</summary>
public sealed class ReportVendorTests(DatabaseFixture database) : VendorTestBase(database)
{
    [Fact]
    public async Task R32IsTheShareOfJobsThatWereServedInTime()
    {
        await FinishAsync(await HireAsync("Alpha"));
        await HireAsync("Beta");

        Api.Clock.Advance(TimeSpan.FromHours(5));

        Assert.Equal((50m, 1m, 2m), (await Admin.ReportAsync("R32")).Share);
    }

    [Fact]
    public async Task R33IsTheAverageOfTheRatings()
    {
        foreach (var (name, score) in new[] { ("Alpha", 5), ("Beta", 2) })
        {
            var hired = await HireAsync(name);
            await FinishAsync(hired);
            await SucceedAsync(Admin.PostAsync($"vendor-jobs/{hired.Job}/rating", new { score, comment = "Seen." }));
        }

        Assert.Equal((3.5m, 7m, 2m), (await Admin.ReportAsync("R33")).Share);
    }
}
