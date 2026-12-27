using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A round of cleaning goes from label to label, and is complete only when every place was cleaned.</summary>
public sealed class CleaningRoundTests(DatabaseFixture database, StorageFixture storage)
    : CleaningTestBase(database, storage), IClassFixture<StorageFixture>
{
    private static readonly (HttpStatusCode, string) OwnWork = (HttpStatusCode.Forbidden, "cleaning.own_work");

    private static (int Confirmed, int Cleaned, bool IsComplete) ProgressOf(JsonElement round)
    {
        var item = ItemOf(round);
        return (item.GetProperty("confirmed").GetInt32(), item.GetProperty("cleaned").GetInt32(),
            item.GetProperty("isComplete").GetBoolean());
    }

    [Fact]
    public async Task ARoundWithTwoOfThreePlacesConfirmedIsNotComplete()
    {
        var round = await StartedCleaningAsync();
        await CleanAsync(round, 0);
        await CleanAsync(round, 1);

        var open = await CleaningAsync(round);
        Assert.Equal((2, 2, false), ProgressOf(open));
        Assert.Equal("InProgress", StateOf(open));
        Assert.Equal(IdOf(StopOf(round, 2)), open.GetProperty("nextCheckpointId").GetGuid());

        // The round ends without the third place, and is still not complete.
        var ended = await LeaveOutAsync(Walker, round, 2);
        Assert.Equal(HttpStatusCode.OK, ended.Status);
        Assert.Equal((2, 2, false), ProgressOf(ended.Body));
        Assert.Equal("Incomplete", StateOf(ended.Body));

        // Not even the word of the supervisor changes that.
        var accepted = await CheckAsync(Planner, round);
        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.Equal((2, 2, false), ProgressOf(accepted.Body));
        Assert.Equal("Incomplete", StateOf(accepted.Body));
    }

    [Fact]
    public async Task ARoundWithEveryPlaceConfirmedAndCleanedIsComplete()
    {
        var round = await StartedCleaningAsync();
        await CleanAsync(round, 0);
        await CleanAsync(round, 1);
        var last = await PrepareAsync(round, 2);

        // The third label is read, but its work is not handed in.
        Assert.Equal((3, 2, false), ProgressOf(await CleaningAsync(round)));
        await SubmitAsync(last);

        var ended = await CleaningAsync(round);
        Assert.Equal((3, 3, true), ProgressOf(ended));
        Assert.Equal("AwaitingCheck", StateOf(ended));
        Assert.All(StopsOf(ended), row => Assert.NotNull(TextOf(row, "confirmedByName")));
        Assert.Equal(JsonValueKind.Null, ended.GetProperty("makeUpRoundId").ValueKind);
    }

    [Fact]
    public async Task TheLabelOfAnotherPlaceIsRefused()
    {
        var round = await StartedCleaningAsync(Places[0], Places[1]);
        var inside = await ConfirmAsync(Walker, round, 0, CodeOf("OFFICE"));
        var outside = await ConfirmAsync(Walker, round, 0, await LabelAsync(Hall));
        var unknown = await ConfirmAsync(Walker, round, 0, "2222222222");
        var none = await ConfirmAsync(Walker, round, 0, "not a code");

        Assert.All([inside, outside, unknown, none], answer => Assert.Equal(WrongPlace, answer.Refusal));
        var after = await CleaningAsync(round);
        Assert.Equal((0, 0, false), ProgressOf(after));
        Assert.Equal(JsonValueKind.Null, StopOf(after, 0).GetProperty("inspectionId").ValueKind);
        Assert.Equal(HttpStatusCode.Created, (await ConfirmAsync(Walker, round, 0, CodeOf("KITCHEN"))).Status);
    }

    [Fact]
    public async Task ALabelThatWasReplacedIsRefused()
    {
        var round = await StartedCleaningAsync(Places[0]);
        var present = await LabelAsync(Places[0]);

        Assert.Equal(WrongPlace, (await ConfirmAsync(Walker, round, 0, CodeOf("KITCHEN"))).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await ConfirmAsync(Walker, round, 0, present)).Status);
    }

    /// <summary>A camera reads the whole address. A person types the code as it comes.</summary>
    [Theory]
    [InlineData("https://fm.example.test/l/{0}")]
    [InlineData("https://fm.example.test/l/{0}/")]
    [InlineData(" {0} ")]
    public async Task TheCodeCanBeScannedOrTyped(string shape)
    {
        var round = await StartedCleaningAsync(Places[0]);

        var confirmed = await ConfirmAsync(
            Walker, round, 0, shape.Replace("{0}", CodeOf("KITCHEN"), StringComparison.Ordinal));

        Assert.True(confirmed.Status == HttpStatusCode.Created, $"confirm: {confirmed.Status} {confirmed.Body}");
    }

    [Fact]
    public async Task AMissingCodeNamesItsField() =>
        Assert.Equal(["code"], (await ConfirmAsync(Walker, await StartedCleaningAsync(Places[0]), 0, " ")).Fields);

    [Fact]
    public async Task ThePlacesComeInTheirOrder()
    {
        var round = await StartedCleaningAsync();

        Assert.Equal(NotNext, (await ConfirmAsync(Walker, round, 1, CodeOf("OFFICE"))).Refusal);
        Assert.Equal(NotNext, (await LeaveOutAsync(Walker, round, 2)).Refusal);
        await CleanAsync(round, 0);
        Assert.Equal(NotNext, (await ConfirmAsync(Walker, round, 0, CodeOf("KITCHEN"))).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await ConfirmAsync(Walker, round, 1, CodeOf("OFFICE"))).Status);
    }

    /// <summary>The page of an inspection leads back to its round, and only a round of cleaning has the page of cleaning.</summary>
    [Fact]
    public async Task APlaceSaysThatItsRoundIsOneOfCleaning()
    {
        var place = await PrepareAsync(await StartedCleaningAsync(Places[0]), 0);
        var checkpoint = (await OpenAsync(Walker, await StartedRoundAsync(await PublishedAsync()), 0)).Id;

        Assert.True(ItemOf(await Walker.ReadAsync($"inspections/{place}")).GetProperty("isCleaningRound").GetBoolean());
        Assert.False(ItemOf(await Walker.ReadAsync($"inspections/{checkpoint}")).GetProperty("isCleaningRound").GetBoolean());
    }

    [Fact]
    public async Task TheRoutesOfInspectionsDoNotLeadAroundTheLabel()
    {
        var round = await StartedCleaningAsync(Places[0]);
        var plain = await Walker.ReadAsync($"{Rounds}/{IdOf(round)}");

        Assert.Equal(NotConfirmed, (await OpenAsync(Walker, plain, 0)).Refusal);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "cleaning.only_left_out"),
            (await SettleAsync(Walker, plain, 0, "NotApplicable")).Refusal);
        Assert.Equal((0, 0, false), ProgressOf(await CleaningAsync(round)));
    }

    /// <summary>The label was read already, so a cancelled inspection can begin again without it.</summary>
    [Fact]
    public async Task TheFirstConfirmationStays()
    {
        var round = await StartedCleaningAsync(Places[0]);
        var first = await ArriveAsync(Walker, round, 0);
        var before = StopsOf(await CleaningAsync(round))[0].GetProperty("confirmedAt").GetDateTimeOffset();
        Assert.Equal((HttpStatusCode.Conflict, "inspection.already_open"),
            (await ConfirmAsync(Walker, round, 0, CodeOf("KITCHEN"))).Refusal);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var cancelled = await CancelAsync(Planner, first);
        Assert.True(cancelled.Status == HttpStatusCode.OK, $"cancel: {cancelled.Status} {cancelled.Body}");

        await ArriveAsync(Walker, round, 0);

        var after = await CleaningAsync(round);
        Assert.Equal(1, ProgressOf(after).Confirmed);
        Assert.Equal(before, StopsOf(after)[0].GetProperty("confirmedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task APlaceIsHandedInWithAPhotoBeforeAndOneAfter()
    {
        var round = await StartedCleaningAsync(Places[0]);
        var inspection = await ArriveAsync(Walker, round, 0);
        await AnswerAsync(Walker, inspection, Seal, 0, YesNo(Seal, true));

        var none = await StepAsync(Walker, inspection, "submit");
        await SendPhotoAsync(inspection, Before);
        await Organization.PassFilesAsync();
        var onlyBefore = await StepAsync(Walker, inspection, "submit");
        await SendPhotoAsync(inspection, After);
        await Organization.PassFilesAsync();
        await SubmitAsync(inspection);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "inspection.incomplete"), none.Refusal);
        Assert.Equal(
            [Before.ToString(), After.ToString()], none.Fields.Order(StringComparer.Ordinal));
        Assert.Equal([After.ToString()], onlyBefore.Fields);
        var evidence = (await Walker.ReadAsync($"{Inspections}/{inspection}")).GetProperty("evidence");
        Assert.Equal(
            [Before, After], evidence.EnumerateArray().Select(piece => piece.GetProperty("fieldId").GetGuid()));
    }

    [Fact]
    public async Task APlaceIsLeftOutWithAReasonAndMadeUpForOnce()
    {
        var round = await StartedCleaningAsync();
        Assert.Equal(["reason"], (await LeaveOutAsync(Walker, round, 0, " ")).Fields);

        Assert.Equal(HttpStatusCode.OK, (await LeaveOutAsync(Walker, round, 0, "The door is locked.")).Status);
        await CleanAsync(round, 1);
        await CleanAsync(round, 2);

        var ended = await CleaningAsync(round);
        Assert.Equal(("LeftOut", "The door is locked."),
            (TextOf(StopOf(ended, 0), "outcome"), TextOf(StopOf(ended, 0), "outcomeReason")));
        var makeUp = await CleaningAsync(ended.GetProperty("makeUpRoundId").GetGuid());
        var item = ItemOf(makeUp);
        Assert.Equal(("MakeUp", IdOf(round)), (TextOf(item, "repeats"), item.GetProperty("repeatsRoundId").GetGuid()));
        Assert.Equal(("InProgress", "Early"), (StateOf(makeUp), TextOf(item, "shift")));
        Assert.Equal("KITCHEN", StopOf(makeUp, 0).GetProperty("path").EnumerateArray().Last().GetString());
        Assert.Single(StopsOf(makeUp));

        // A place that is left out again stays with the planners. Rounds do not follow each other without an end.
        var again = await LeaveOutAsync(Walker, makeUp, 0, "Still locked.");
        Assert.Equal("Incomplete", StateOf(again.Body));
        Assert.Equal(JsonValueKind.Null, again.Body.GetProperty("makeUpRoundId").ValueKind);
    }

    [Fact]
    public async Task ASupervisorWhoDidNotCleanAcceptsTheRound()
    {
        var round = await StartedCleaningAsync(Places[0]);
        Assert.Equal(NotToCheck, (await CheckAsync(Planner, round)).Refusal);
        await CleanAsync(round, 0);
        Assert.Equal(Forbidden, (await CheckAsync(Walker, round)).Refusal);
        Assert.True((await CleaningAsync(round)).GetProperty("canCheck").GetBoolean());
        Assert.False((await Walker.ReadAsync($"{CleaningRounds}/{IdOf(round)}")).GetProperty("canCheck").GetBoolean());

        var accepted = await CheckAsync(Planner, round, reason: "Very clean.");

        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.Equal("Accepted", StateOf(accepted.Body));
        var check = accepted.Body.GetProperty("check");
        Assert.Equal(("Accepted", "Very clean."), (TextOf(check, "verdict"), TextOf(check, "reason")));
        Assert.False(accepted.Body.GetProperty("canCheck").GetBoolean());
        Assert.Equal(NotToCheck, (await CheckAsync(Planner, round)).Refusal);
    }

    [Fact]
    public async Task NobodyChecksTheirOwnWork()
    {
        var (both, member, _) = await SignInAsync("both", Role.Technician);
        await Organization.GrantAsync(member, Organization.FacilityId, Role.Planner);
        var program = await TryAddCleaningAsync(
            Daily(new { locationId = Places[0], procedureId = Procedure, assigneeId = member }), Terms());
        Assert.True(program.Status == HttpStatusCode.Created, $"program: {program.Status} {program.Body}");
        var started = await both.PostAsync($"{CleaningPrograms}/{program.Id}/rounds", new { });
        Assert.True(started.Status == HttpStatusCode.Created, $"round: {started.Status} {started.Body}");
        var round = started.Body;
        await ArriveAsync(both, round, 0);
        Assert.Equal(HttpStatusCode.OK, (await LeaveOutAsync(both, round, 0)).Status);

        Assert.Equal(OwnWork, (await CheckAsync(both, round)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await CheckAsync(Planner, round)).Status);
    }

    [Fact]
    public async Task PlacesAreCleanedAgainWithAReason()
    {
        var round = await StartedCleaningAsync();
        await CleanAsync(round, 0);
        await CleanAsync(round, 1);
        await LeaveOutAsync(Walker, round, 2);
        var (cleaned, leftOut) = (IdOf(StopOf(round, 1)), IdOf(StopOf(round, 2)));

        Assert.Equal(["checkpointIds", "reason"],
            (await CheckAsync(Planner, round, "CleanAgain")).Fields.Order(StringComparer.Ordinal));
        Assert.Equal(["checkpointIds"], (await CheckAsync(Planner, round, "CleanAgain", "Dirty.", cleaned, leftOut)).Fields);
        Assert.Equal(["checkpointIds"], (await CheckAsync(Planner, round, "Accepted", null, cleaned)).Fields);

        var sentBack = await CheckAsync(Planner, round, "CleanAgain", "Stains under the desk.", cleaned);

        Assert.True(sentBack.Status == HttpStatusCode.OK, $"check: {sentBack.Status} {sentBack.Body}");
        Assert.Equal("SentBack", StateOf(sentBack.Body));
        var again = await CleaningAsync(sentBack.Body.GetProperty("againRoundId").GetGuid());
        Assert.Equal("CleanAgain", TextOf(ItemOf(again), "repeats"));
        Assert.Equal("OFFICE", StopOf(again, 0).GetProperty("path").EnumerateArray().Last().GetString());
        Assert.Single(StopsOf(again));

        // The places that were left out have a round of their own.
        Assert.NotEqual(JsonValueKind.Null, sentBack.Body.GetProperty("makeUpRoundId").ValueKind);
    }

    [Fact]
    public async Task TwoChecksAtOnceLeaveOne()
    {
        var round = await StartedCleaningAsync(Places[0]);
        await CleanAsync(round, 0);
        var second = await SignInAsync("second", Role.Planner);
        var stop = IdOf(StopOf(round, 0));

        var answers = await Task.WhenAll(
            CheckAsync(Planner, round, "CleanAgain", "Dirty.", stop),
            CheckAsync(second.Client, round, "CleanAgain", "Dirty.", stop));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(NotToCheck, answers.Single(answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.cleaning_rounds WHERE tenant_id = $1 AND repeats = 'CleanAgain'", Organization.Id));
    }

    [Fact]
    public async Task RoundsThatNobodyFinishedInTimeAreLateOrMissed()
    {
        var program = await AddCleaningAsync(places: [Places[0], Places[1]]);
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        var planned = Assert.Single(ItemsOf(await Planner.ReadAsync($"{CleaningRounds}?programId={program.Id}")));
        var waiting = await CleaningAsync(IdOf(planned));
        var begun = await StartCleaningAsync(program.Id);
        await CleanAsync(begun, 0);
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        Assert.Equal("Late", StateOf(await CleaningAsync(begun)));
        Assert.Equal("Missed", StateOf(await CleaningAsync(waiting)));
        Assert.Equal(Missed, (await ConfirmAsync(Walker, waiting, 0, CodeOf("KITCHEN"))).Refusal);

        // Whoever has begun can still finish.
        await CleanAsync(begun, 1);
        Assert.Equal("AwaitingCheck", StateOf(await CleaningAsync(begun)));
    }

    [Fact]
    public async Task ACleaningRoundStandsInItsOwnLists()
    {
        var cleaning = await StartedCleaningAsync(Places[0]);
        var inspecting = await StartedRoundAsync(Procedure);

        Assert.Equal(IdOf(cleaning), IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync(CleaningRounds)))));
        Assert.Equal(IdOf(cleaning), IdOf(Assert.Single(ItemsOf(await Walker.ReadAsync($"{CleaningRounds}?mine=true")))));
        Assert.Equal(IdOf(inspecting), IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync(Rounds)))));
        Assert.Empty(ItemsOf(await Planner.ReadAsync($"{CleaningRounds}?zoneId={Hall}")));
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.GetAsync($"{CleaningRounds}/{IdOf(inspecting)}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CheckAsync(Planner, inspecting)).Status);
    }

    [Fact]
    public async Task ASecondTechnicianCannotStandInForThePersonOfThePlace()
    {
        var round = await StartedCleaningAsync(Places[0]);
        var other = await SignInAsync("other", Role.Technician);

        var refused = await ConfirmAsync(other.Client, round, 0, CodeOf("KITCHEN"));

        Assert.Contains(refused.Status, new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        Assert.Equal((0, 0, false), ProgressOf(await CleaningAsync(round)));
    }

    [Fact]
    public async Task ARepeatedRequestConfirmsOnce()
    {
        var round = await StartedCleaningAsync(Places[0]);
        var address = $"{CleaningRounds}/{IdOf(round)}/checkpoints/{IdOf(StopOf(round, 0))}/confirm";
        var key = Guid.NewGuid().ToString();

        var first = await Walker.PostAsync(address, new { code = CodeOf("KITCHEN") }, key);
        var second = await Walker.PostAsync(address, new { code = CodeOf("KITCHEN") }, key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), second.Refusal);
        Assert.Equal(1, ProgressOf(await CleaningAsync(round)).Confirmed);
    }
}
