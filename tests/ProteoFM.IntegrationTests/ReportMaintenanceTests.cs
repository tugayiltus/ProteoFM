using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about maintenance plans.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ReportMaintenanceTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    [Fact]
    public async Task R12IsTheShareOfPeriodsThatWereDoneInTime()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        await GoToAsync(At(first));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New bearing." });
        await ActAsync(Planner, work, "close");
        await GoToAsync(At(first.AddDays(1)).AddMinutes(1));
        await SweepAsync();

        Assert.Equal(
            (50m, 1m, 2m), (await Planner.ReportAsync("R12", $"&from={Text(first)}&to={Text(first.AddDays(2))}")).Share);
    }

    [Fact]
    public async Task R13AndR14CountComingAndMissedPeriods()
    {
        await PlanAsync(Daily());
        var first = Today.AddDays(1);
        var ahead = $"&from={Text(first)}&to={Text(first.AddDays(2))}";
        Assert.Equal(3, (await Planner.ReportAsync("R13", ahead)).Value);

        await GoToAsync(At(first.AddDays(4)).AddMinutes(1));
        await SweepAsync();

        Assert.Equal(0, (await Planner.ReportAsync("R13", ahead)).Value);
        Assert.Equal(3, (await Planner.ReportAsync("R14", ahead)).Value);
        Assert.Equal(4, (await Planner.ReportAsync("R14", $"&from={Text(first)}&to={Text(first.AddDays(4))}")).Value);
    }
}
