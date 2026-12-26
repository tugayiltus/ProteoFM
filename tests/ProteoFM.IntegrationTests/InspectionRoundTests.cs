using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class InspectionRoundTests(DatabaseFixture database) : InspectionRoundTestBase(database)
{
    private const string NotApplicable = "NotApplicable";
    private const string LeftOut = "LeftOut";

    [Fact]
    public async Task APersonStartsARoundByHand()
    {
        var procedure = await WeighedAsync();
        var program = await AddProgramAsync(Changed(Daily(Stop(procedure)), ("isActive", false)));
        var key = Guid.NewGuid().ToString();

        var started = await Walker.PostAsync($"{Programs}/{program.Id}/rounds", new { }, key);
        var again = await Walker.PostAsync($"{Programs}/{program.Id}/rounds", new { }, key);

        Assert.Equal(HttpStatusCode.Created, started.Status);
        Assert.NotEqual(HttpStatusCode.Created, again.Status);
        var item = ItemOf(started.Body);
        Assert.Equal("InProgress", TextOf(item, "state"));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("periodOn").ValueKind);
        Assert.Single(await RoundsOfAsync(program.Id));
    }

    [Fact]
    public async Task ACheckpointThatDoesNotApplyLeavesTheDivisor()
    {
        var procedure = await WeighedAsync();
        var round = await StartedRoundAsync(procedure, procedure, procedure);

        await InspectAsync(round, 0, isDry: true);
        Assert.Equal(HttpStatusCode.OK, (await SettleAsync(Walker, round, 1, NotApplicable)).Status);
        await InspectAsync(round, 2, isDry: false);

        // 100 and 0 by two, not by three.
        var item = ItemOf(await RoundAsync(round));
        Assert.Equal("Finished", TextOf(item, "state"));
        Assert.Equal(3, item.GetProperty("settled").GetInt32());
        Assert.Equal(50m, item.GetProperty("score").GetDecimal());
    }

    [Fact]
    public async Task ARoundWithoutACountedCheckpointHasNoScore()
    {
        // The first procedure has no weights.
        var round = await StartedRoundAsync(await PublishedAsync(), await WeighedAsync());

        await InspectAsync(round, 0, isDry: true);
        await SettleAsync(Walker, round, 1, NotApplicable);

        var item = ItemOf(await RoundAsync(round));
        Assert.Equal("Finished", TextOf(item, "state"));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("score").ValueKind);
        Assert.False(item.GetProperty("isNonconforming").GetBoolean());
    }

    [Fact]
    public async Task ACheckpointThatIsLeftOutKeepsItsReasonAndCounts()
    {
        var procedure = await WeighedAsync();
        var round = await StartedRoundAsync(procedure, procedure);
        await InspectAsync(round, 0, isDry: true);

        var silent = await SettleAsync(Walker, round, 1, LeftOut, " ");
        var settled = await SettleAsync(Planner, round, 1, LeftOut, "Nobody has the key.");

        Assert.Equal(HttpStatusCode.BadRequest, silent.Status);
        Assert.Equal(["reason"], silent.Fields);
        var stop = StopsOf(settled.Body)[1];
        Assert.Equal(LeftOut, TextOf(stop, "outcome"));
        Assert.Equal("Nobody has the key.", TextOf(stop, "outcomeReason"));
        Assert.NotNull(TextOf(stop, "outcomeByName"));
        Assert.Equal(50m, ItemOf(settled.Body).GetProperty("score").GetDecimal());
    }

    [Fact]
    public async Task ACriticalFailureMakesTheRoundNonconforming()
    {
        var procedure = await WeighedAsync();
        var round = await StartedRoundAsync(procedure, procedure);

        await InspectAsync(round, 0, isDry: false);
        await InspectAsync(round, 1, isDry: true);

        Assert.True(ItemOf(await RoundAsync(round)).GetProperty("isNonconforming").GetBoolean());
    }

    [Fact]
    public async Task OnlyTheNextCheckpointOpens()
    {
        var procedure = await WeighedAsync();
        var round = await StartedRoundAsync(procedure, procedure);
        Assert.Equal(IdOf(StopsOf(round)[0]), round.GetProperty("nextCheckpointId").GetGuid());

        Assert.Equal(NotNext, (await OpenAsync(Walker, round, 1)).Refusal);
        Assert.Equal(NotNext, (await SettleAsync(Planner, round, 1, LeftOut)).Refusal);
        await InspectAsync(round, 0, isDry: true);

        // What is settled stays settled.
        Assert.Equal(NotNext, (await OpenAsync(Walker, round, 0)).Refusal);
        Assert.Equal(NotNext, (await SettleAsync(Planner, round, 0, LeftOut)).Refusal);
        var next = await RoundAsync(round);
        Assert.Equal(IdOf(StopsOf(round)[1]), next.GetProperty("nextCheckpointId").GetGuid());
    }

    [Fact]
    public async Task AnInspectionOfARoundHasThePlaceAndTheTimeOfTheRound()
    {
        var round = await StartedRoundAsync(await WeighedAsync());

        var opened = await OpenAsync(Walker, round, 0);

        var item = ItemOf(opened.Body);
        Assert.Equal(IdOf(round), item.GetProperty("roundId").GetGuid());
        Assert.Equal("HALL", item.GetProperty("path").EnumerateArray().Last().GetString());
        Assert.Equal(
            ItemOf(round).GetProperty("dueAt").GetDateTimeOffset(), item.GetProperty("dueAt").GetDateTimeOffset());
        Assert.True(opened.Body.GetProperty("canAnswer").GetBoolean());
        Assert.Equal(
            (HttpStatusCode.Conflict, "inspection.already_open"), (await OpenAsync(Walker, round, 0)).Refusal);
    }

    [Fact]
    public async Task OnlyTheResponsiblePersonOpensACheckpoint()
    {
        var round = await StartedRoundAsync(await WeighedAsync());
        var other = await SignInAsync("other", Role.Technician);

        Assert.Equal(Forbidden, (await OpenAsync(Planner, round, 0)).Refusal);
        Assert.Equal(NotFound, (await OpenAsync(other.Client, round, 0)).Refusal);
        Assert.Empty(ItemsOf(await other.Client.ReadAsync(Rounds)));
        Assert.Single(ItemsOf(await Walker.ReadAsync($"{Rounds}?mine=true&state=InProgress")));
    }

    [Fact]
    public async Task ACancelledInspectionMakesItsCheckpointOpenAgain()
    {
        var round = await StartedRoundAsync(await WeighedAsync());
        var first = await OpenAsync(Walker, round, 0);

        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(Planner, first.Id)).Status);
        await InspectAsync(round, 0, isDry: true);

        Assert.Equal("Finished", TextOf(ItemOf(await RoundAsync(round)), "state"));
    }

    [Fact]
    public async Task SettlingACheckpointCancelsItsOpenInspection()
    {
        var round = await StartedRoundAsync(await WeighedAsync());
        var opened = await OpenAsync(Walker, round, 0);

        var settled = await SettleAsync(Walker, round, 0, LeftOut);

        Assert.Equal(HttpStatusCode.OK, settled.Status);
        var inspection = await Planner.ReadAsync($"{Inspections}/{opened.Id}");
        Assert.Equal("Cancelled", TextOf(ItemOf(inspection), "status"));
        Assert.Equal("The hall is closed.", TextOf(inspection, "cancelReason"));
    }

    [Fact]
    public async Task ARoundKeepsTheVersionOfItsMaking()
    {
        var procedure = await WeighedAsync();
        var round = await StartedRoundAsync(procedure);
        await PublishAsync(procedure, "Is the new seal dry?");

        var opened = await OpenAsync(Walker, round, 0);

        Assert.Equal(1, ItemOf(opened.Body).GetProperty("procedure").GetProperty("number").GetInt32());
    }

    /// <summary>Two requests for the last checkpoint: one settles it, and the other finds it settled.</summary>
    [Fact]
    public async Task TwoPeopleSettleACheckpointOnce()
    {
        var round = await StartedRoundAsync(await WeighedAsync());

        var answers = await Task.WhenAll(
            SettleAsync(Walker, round, 0, LeftOut), SettleAsync(Planner, round, 0, NotApplicable));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Conflict);
    }
}
