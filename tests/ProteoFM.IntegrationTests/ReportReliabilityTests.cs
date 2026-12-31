using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about repairs and standstills.</summary>
public sealed class ReportReliabilityTests(DatabaseFixture database) : DowntimeTestBase(database)
{
    private const string Days = "&from=2026-05-04&to=2026-05-05";
    private static readonly DateTimeOffset Day = new(2026, 5, 4, 0, 0, 0, TimeSpan.Zero);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE tenant_id = $1", Organization.Id);
    }

    [Fact]
    public async Task R16IsTheAverageOfTheRepairs()
    {
        await FinishAsync(await AddWorkOnAsync(Pump, Member), 90);
        await FinishAsync(await AddWorkOnAsync(Pump, Member), 30);

        Assert.Equal(1, Math.Round((await Planner.ReportAsync("R16")).Value!.Value, 2));
    }

    [Fact]
    public async Task R17ToR20CountOverlappingStopsOnce()
    {
        // The first one only begins the time in which the pump is watched.
        await RecordAsync(Stop(Day.AddDays(-5), Day.AddDays(-5).AddHours(1), isPlanned: true));
        await RecordAsync(Stop(Day.AddHours(10), Day.AddHours(14)));
        await RecordAsync(Stop(Day.AddHours(13), Day.AddHours(15)));
        await RecordAsync(Stop(Day.AddHours(12), Day.AddHours(16), isPlanned: true));

        Assert.Equal((42m, 42m, 1m), (await Planner.ReportAsync("R17", Days)).Share);
        Assert.Equal((87.5m, 42m, 48m), (await Planner.ReportAsync("R18", Days)).Share);
        Assert.Equal(5, (await Planner.ReportAsync("R19", Days)).Value);
        Assert.Equal(2, (await Planner.ReportAsync("R20", Days)).Value);
    }

    [Fact]
    public async Task R17WithoutAFailureHasNoData()
    {
        await RecordAsync(Stop(Day.AddDays(-5), Day.AddDays(-5).AddHours(1), isPlanned: true));

        Assert.Null((await Planner.ReportAsync("R17", Days)).Value);
        Assert.Equal(100, (await Planner.ReportAsync("R18", Days)).Value);
    }
}
