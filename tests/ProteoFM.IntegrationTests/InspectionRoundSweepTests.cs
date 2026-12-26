using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due programs of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class InspectionRoundSweepTests(DatabaseFixture database) : InspectionRoundTestBase(database)
{
    [Fact]
    public async Task APeriodIsMadeOnce()
    {
        var program = await AddProgramAsync(Daily(Stop(await WeighedAsync())));
        var day = Today.AddDays(1);
        await SweepAsync();
        Assert.Empty(await RoundsOfAsync(program.Id));

        await GoToAsync(At(day));
        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();

        var round = Assert.Single(await RoundsOfAsync(program.Id));
        Assert.Equal("Waiting", TextOf(round, "state"));
        Assert.Equal(day.ToString("O", null), TextOf(round, "periodOn"));
        Assert.Equal(At(day).AddMinutes(Hour), round.GetProperty("dueAt").GetDateTimeOffset());
        await InspectAsync(await RoundAsync(round), 0, isDry: true);
        Assert.Equal("Finished", TextOf(Assert.Single(await RoundsOfAsync(program.Id)), "state"));
    }

    [Fact]
    public async Task AfterAStandstillEarlierPeriodsAreMissed()
    {
        var program = await AddProgramAsync(Daily(Stop(await WeighedAsync())));

        await GoToAsync(At(Today.AddDays(3)));
        await SweepAsync();

        Assert.Equal(
            ["Waiting", "Missed", "Missed"], (await RoundsOfAsync(program.Id)).Select(round => TextOf(round, "state")));
        Assert.Equal(2, ItemsOf(await Planner.ReadAsync($"{Rounds}?programId={program.Id}&state=Missed")).Count);
        Assert.Empty(ItemsOf(await Walker.ReadAsync(Inspections)));
    }

    [Fact]
    public async Task ARoundThatNobodyBeganIsMissed()
    {
        var program = await AddProgramAsync(Daily(Stop(await WeighedAsync())));
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        var round = await RoundAsync(Assert.Single(await RoundsOfAsync(program.Id)));

        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour));

        Assert.Equal(Missed, (await OpenAsync(Walker, round, 0)).Refusal);
        Assert.Equal(Missed, (await SettleAsync(Planner, round, 0, "LeftOut")).Refusal);
        Assert.Equal("Missed", TextOf(ItemOf(await RoundAsync(round)), "state"));
    }

    [Fact]
    public async Task ARoundThatWasBegunIsLateAndCanBeFinished()
    {
        var procedure = await WeighedAsync();
        var program = await AddProgramAsync(Daily(Stop(procedure), Stop(procedure)));
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        var round = await RoundAsync(Assert.Single(await RoundsOfAsync(program.Id)));
        await InspectAsync(round, 0, isDry: true);

        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour));

        Assert.Equal("Late", TextOf(ItemOf(await RoundAsync(round)), "state"));
        await InspectAsync(round, 1, isDry: true);
        Assert.Equal("Finished", TextOf(ItemOf(await RoundAsync(round)), "state"));
    }

    [Fact]
    public async Task AFacilityOutOfUseStopsItsPrograms()
    {
        var program = await AddProgramAsync(Daily(Stop(await WeighedAsync())));
        await GoToAsync(At(Today.AddDays(1)));
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET is_active = false WHERE tenant_id = $1", Organization.Id);

        await SweepAsync();

        Assert.Empty(await RoundsOfAsync(program.Id));
        Assert.False(ItemOf(await Planner.ReadAsync($"{Programs}/{program.Id}")).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Planner.PostAsync(
            $"{Programs}/{program.Id}/rounds", new { })).Status);
    }
}
