using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about rounds and their forms.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ReportRoundTests(DatabaseFixture database) : InspectionRoundTestBase(database)
{
    [Fact]
    public async Task R23IsTheShareOfPlannedRoundsThatWereFinished()
    {
        var program = await AddProgramAsync(Daily(Stop(await WeighedAsync())));
        var first = Today.AddDays(1);
        await GoToAsync(At(first));
        await SweepAsync();
        await InspectAsync(await RoundAsync(Assert.Single(await RoundsOfAsync(program.Id))), 0, isDry: true);
        await GoToAsync(At(first.AddDays(1)));
        await SweepAsync();
        await GoToAsync(At(first.AddDays(1), Morning + Hour + 1));

        Assert.Equal((50m, 1m, 2m), (await Planner.ReportAsync("R23")).Share);
    }

    [Fact]
    public async Task R24AndR25JudgeTheFormsThatWereHandedIn()
    {
        var procedure = await WeighedAsync();
        var round = await StartedRoundAsync(procedure, procedure);
        await InspectAsync(round, 0, isDry: true);
        await InspectAsync(round, 1, isDry: false);

        Assert.Equal((50m, 100m, 2m), (await Planner.ReportAsync("R24")).Share);
        Assert.Equal(1, (await Planner.ReportAsync("R25")).Value);
        // A round by hand was not planned.
        Assert.Null((await Planner.ReportAsync("R23")).Value);
    }
}
