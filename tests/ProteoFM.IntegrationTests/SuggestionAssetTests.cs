using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Which asset the words mean, what is known about it, and who could do the work (A22, A29).</summary>
[Collection(nameof(RunsAlone))]
public sealed class SuggestionAssetTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    private const string Words = "The hydraulic press loses oil.";
    private const string Press = "Hydraulic press";
    /// <summary>Two of them, one after the other, have to end within the hour that is left of the shift.</summary>
    private const int Estimate = 15;

    [Fact]
    public async Task TwoPressesOfTheSameNameNeedTheChoiceOfAPerson()
    {
        var works = await CountAsync(Works);
        var first = await AddAssetAsync("PR-100", Press);
        var second = await AddAssetAsync("PR-200", Press);
        var id = await SuggestAsync(Words);
        var read = await CompleteAsync(id);

        Assert.True(read.GetProperty("needsChoice").GetBoolean());
        Assert.Null(ValueOf(read, SuggestionFields.Asset));
        Assert.Equal(
            new[] { first, second }.Order(),
            read.GetProperty("assets").EnumerateArray().Select(asset => asset.GetProperty("id").GetGuid()).Order());
        Assert.Equal(ChoiceNeeded, (await ApproveAsync(id)).Refusal);
        Assert.Equal(works, await CountAsync(Works));

        await ChangeAsync(id, ("assetId", second));
        var work = WorkOf(await ApproveAsync(id));
        Assert.Equal(second, await AssetOfAsync(work));
    }

    [Fact]
    public async Task OneClearNameIsTheAssetAndAPersonCanSayOtherwise()
    {
        var asset = await AddAssetAsync("PR-100", Press);
        var id = await SuggestAsync(Words);

        var read = await ReadAsync(id);
        Assert.False(read.GetProperty("needsChoice").GetBoolean());
        Assert.Equal($"{asset}", ValueOf(read, SuggestionFields.Asset));
        Assert.Equal(Press, TextOf(FieldOf(read, SuggestionFields.Asset), "label"));
        await CompleteAsync(id);
        await ChangeAsync(id, ("assetId", null), ("isAssetDecided", true));

        Assert.Null(await AssetOfAsync(WorkOf(await ApproveAsync(id))));
    }

    [Fact]
    public async Task AnApprovedSuggestionStillShowsTheAssetThatTheWordsNamed()
    {
        var asset = await AddAssetAsync("PR-100", Press);
        await SolvedAsync(asset, "Replaced the seal.");
        var id = await SuggestAsync(Words);
        await CompleteAsync(id);
        var before = FieldOf(await ReadAsync(id), SuggestionFields.Asset).GetRawText();

        var work = WorkOf(await ApproveAsync(id));

        var read = await ReadAsync(id);
        Assert.Equal("Approved", TextOf(read, "state"));
        Assert.Equal(asset, await AssetOfAsync(work));
        Assert.Equal($"{asset}", ValueOf(read, SuggestionFields.Asset));
        Assert.Equal(before, FieldOf(read, SuggestionFields.Asset).GetRawText());
        Assert.Equal("Replaced the seal.", TextOf(Assert.Single(read.GetProperty("grounds").EnumerateArray()), "text"));
        Assert.DoesNotContain(
            SuggestionFields.Asset,
            read.GetProperty("decision").GetProperty("changes").EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public async Task ALowConfidenceNeedsAChoiceAlsoWhenThereIsOnlyOne()
    {
        await AddAssetAsync("PR-100", "Press for bearings");
        var id = await SuggestAsync(Words);
        await CompleteAsync(id);

        Assert.True((await ReadAsync(id)).GetProperty("needsChoice").GetBoolean());
        Assert.Equal(ChoiceNeeded, (await ApproveAsync(id)).Refusal);

        await ChangeAsync(id, ("isAssetDecided", true));
        Assert.Null(await AssetOfAsync(WorkOf(await ApproveAsync(id))));
    }

    [Fact]
    public async Task OnlyTheSiteOfTheSuggestionIsSearched()
    {
        var site = await Admin.AddFacilityAsync("SITE-2");
        var here = await AddAssetAsync("PR-100", Press);
        await AddAssetAsync("PR-200", Press, site);

        var read = await ReadAsync(await SuggestAsync(Words));

        Assert.Equal(here, Assert.Single(read.GetProperty("assets").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.False(read.GetProperty("needsChoice").GetBoolean());
    }

    /// <summary>The database compares the name itself, and Turkish writes a capital i with a dot.</summary>
    [Theory]
    [InlineData("The itfaiye is blocked.")]
    [InlineData("The \u0130TFA\u0130YE is blocked.")]
    public async Task ANameWithACapitalDottedIIsFound(string text)
    {
        var asset = await AddAssetAsync("IT-100", "\u0130tfaiye");

        var read = await ReadAsync(await SuggestAsync(text));

        Assert.Equal($"{asset}", ValueOf(read, SuggestionFields.Asset));
        Assert.False(read.GetProperty("needsChoice").GetBoolean());
    }

    [Fact]
    public async Task ThePrintedLabelNamesItsAssetInEveryWayOfWritingIt()
    {
        var asset = await AddAssetAsync("PR-100", Press);
        await AddAssetAsync("LX-100", "Lift");
        var code = await PrintLabelAsync(asset);

        foreach (var typed in new[] { code, code.ToLowerInvariant(), $"{code[..5]} {code[5..]}", $"{code[..5]}-{code[5..]}" })
        {
            var read = await ReadAsync(await SuggestAsync($"Label {typed}: oil on the floor."));

            Assert.Equal($"{asset}", ValueOf(read, SuggestionFields.Asset));
            Assert.Equal(asset, Assert.Single(read.GetProperty("assets").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.False(read.GetProperty("needsChoice").GetBoolean());
        }

        Assert.Empty(await FoundAsync($"Label {code}7: oil on the floor."));
    }

    [Fact]
    public async Task AWithdrawnLabelAndALabelOfAnotherSiteNameNothing()
    {
        var site = await Admin.AddFacilityAsync("SITE-2");
        var asset = await AddAssetAsync("PR-100", Press);
        var elsewhere = await PrintLabelAsync(await AddAssetAsync("PR-200", Press, site));
        var withdrawn = await PrintLabelAsync(asset);
        var valid = await PrintLabelAsync(asset);

        Assert.Empty(await FoundAsync($"Label {withdrawn}: oil on the floor."));
        Assert.Empty(await FoundAsync($"Label {elsewhere}: oil on the floor."));
        Assert.Equal([asset], await FoundAsync($"Label {valid}: oil on the floor."));
    }

    [Fact]
    public async Task GroundsAreTheProceduresAndSolutionsOfThisAssetOnly()
    {
        await TurnOnAsync();
        var site = await Admin.AddFacilityAsync("SITE-2");
        var asset = await AddAssetAsync("PR-100", Press);
        var elsewhere = await AddAssetAsync("PR-200", Press, site);
        var neighbour = await AddAssetAsync("LX-100", "Lift");
        var solved = await SolvedAsync(asset, "Replaced the seal.");
        await SolvedAsync(elsewhere, "Secret of the other site.", site);
        await SolvedAsync(neighbour, "Oiled the rope.");
        var procedure = await PublishedAsync("Check the seal");
        await SaveWorkAsync(("assetId", asset), ("procedure", new { procedureId = procedure, number = 1 }));
        Drafter.Answer = question => Drafted((SuggestionFields.Steps, "Replace the seal.")) with
        {
            Grounds = [solved, elsewhere, .. question.Grounds.Select(ground => ground.Id)],
        };

        var id = await SuggestAsync(Words);
        await DeliverAsync();

        var sent = Assert.Single(Drafter.Calls).Question.Grounds;
        Assert.Equal(2, sent.Count);
        Assert.Contains(sent, ground => ground.Id == solved && ground.Text == "Replaced the seal.");
        var read = await ReadAsync(id);
        var grounds = read.GetProperty("grounds").EnumerateArray().ToList();
        Assert.Equal(["Procedure", "Work"], grounds.Select(ground => TextOf(ground, "kind")).Order(StringComparer.Ordinal));
        Assert.All(grounds, ground => Assert.True(ground.GetProperty("isCited").GetBoolean()));
        Assert.DoesNotContain("Secret", read.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("rope", read.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASolutionOfAHiddenCategoryReachesNeitherTheServerNorThePerson()
    {
        await TurnOnAsync(("sendsSensitive", true));
        var asset = await AddAssetAsync("PR-100", Press);
        var secret = await AddCategoryAsync();
        await SolvedAsync(asset, "Hidden solution.", category: secret);
        var handler = await SignInAsync("handler", Role.Planner);
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(secret, await CreateTeamAsync(handler.Member))).Status);

        var id = await SuggestAsync(Words);
        await DeliverAsync();

        Assert.Empty(Assert.Single(Drafter.Calls).Question.Grounds);
        Assert.Empty((await ReadAsync(id)).GetProperty("grounds").EnumerateArray());
        Assert.Single((await ReadAsync(id, handler.Client)).GetProperty("grounds").EnumerateArray());
    }

    [Fact]
    public async Task TheSymptomTheClassTheGroundAndTheCauseStayApart()
    {
        await TurnOnAsync();
        var asset = await AddAssetAsync("PR-100", Press);
        await SolvedAsync(asset, "Replaced the seal.");
        Drafter.Answer = _ => Drafted((SuggestionFields.WorkType, $"{WorkType}"), (SuggestionFields.Summary, "Oil below the press."));

        var id = await SuggestAsync(Words);
        await DeliverAsync();

        var read = await ReadAsync(id);
        Assert.Equal(Words, ValueOf(read, SuggestionFields.Symptom));
        Assert.Equal($"{WorkType}", ValueOf(read, SuggestionFields.WorkType));
        Assert.Equal("Oil below the press.", ValueOf(read, SuggestionFields.Summary));
        Assert.Equal("Replaced the seal.", TextOf(Assert.Single(read.GetProperty("grounds").EnumerateArray()), "text"));
        Assert.Equal(JsonValueKind.Null, read.GetProperty("confirmedCause").ValueKind);
    }

    [Fact]
    public async Task ThePreviewNamesTeamStartAndEndAndTheApprovalLooksAtTheCalendarAgain()
    {
        await AddAssetAsync("PR-100", Press);
        var technician = await SignInAsync("tech", Role.Technician);
        await AddRunningShiftAsync(technician.Member);
        var team = await CreateTeamAsync(Planner.Member, technician.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, team)).Status);
        var id = await SuggestAsync(Words);
        await CompleteAsync(id);
        await ChangeAsync(id, ("estimateMinutes", Estimate));

        var preview = await Planner.Client.ReadAsync($"{Suggestions}/{id}/preview");

        Assert.Equal(Press, TextOf(preview.GetProperty("asset"), "name"));
        Assert.Equal(team, preview.GetProperty("team").GetProperty("id").GetGuid());
        Assert.Equal(technician.Member, preview.GetProperty("person").GetProperty("id").GetGuid());
        var startsAt = preview.GetProperty("startsAt").GetDateTimeOffset();
        Assert.Equal(startsAt.AddMinutes(Estimate), preview.GetProperty("endsAt").GetDateTimeOffset());
        Assert.Equal(0L, await CountAsync("org.bookings"));

        // Somebody else plans the same person for the same time.
        var other = await SaveWorkAsync(("estimateMinutes", Estimate));
        var taken = await Planner.Client.PostAsync("bookings", new
        {
            workOrderId = other,
            workOrderVersion = (await WorkAsync(other)).GetProperty("version").GetInt32(),
            membershipId = technician.Member,
            startsAt,
            minutes = Estimate,
        });
        Assert.True(taken.Status == HttpStatusCode.Created, $"booking: {taken.Status} {taken.Body}");
        var works = await CountAsync(Works);
        var assignment = new { teamId = team };

        var refused = await ApproveAsync(id, assignment: assignment, start: new { membershipId = technician.Member, startsAt });
        Assert.Equal((HttpStatusCode.Conflict, "schedule.overlap"), refused.Refusal);
        Assert.Equal(works, await CountAsync(Works));
        Assert.Equal("Open", TextOf(await ReadAsync(id), "state"));

        var later = new { membershipId = technician.Member, startsAt = startsAt.AddMinutes(Estimate - 1) };
        Assert.Equal(
            (HttpStatusCode.Conflict, "schedule.overlap"),
            (await ApproveAsync(id, assignment: assignment, start: later)).Refusal);
        var free = new { membershipId = technician.Member, startsAt = startsAt.AddMinutes(Estimate) };
        var work = WorkOf(await ApproveAsync(id, assignment: assignment, start: free));
        Assert.Equal(
            1L, await Organization.ExecuteAsync("SELECT count(*) FROM org.bookings WHERE work_order_id = $1", work));
        Assert.Equal(works + 1, await CountAsync(Works));
    }

    [Fact]
    public async Task ThePreviewNamesAnAssetThatTheWordsDoNotName()
    {
        var lift = await AddAssetAsync("LX-100", "Lift");
        var id = await SuggestAsync(Words);
        await ChangeAsync(id, ("assetId", lift));
        Assert.Empty((await ReadAsync(id)).GetProperty("assets").EnumerateArray());

        var asset = (await Planner.Client.ReadAsync($"{Suggestions}/{id}/preview")).GetProperty("asset");

        Assert.Equal(lift, asset.GetProperty("id").GetGuid());
        Assert.Equal(("LX-100", "Lift"), (TextOf(asset, "code"), TextOf(asset, "name")));
        Assert.NotEmpty(asset.GetProperty("place").EnumerateArray());

        // The source can have chosen it too, before anybody looked at the suggestion.
        var chosen = await SuggestAsync(Words, asset: lift);
        var preview = await Planner.Client.ReadAsync($"{Suggestions}/{chosen}/preview");
        Assert.Equal(lift, preview.GetProperty("asset").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ABookedPersonAndAnotherAssigneeDoNotGoTogether()
    {
        var id = await SuggestAsync();
        await CompleteAsync(id);

        var refused = await ApproveAsync(
            id, assignment: new { assigneeId = Planner.Member },
            start: new { membershipId = Planner.Member, startsAt = Api.Clock.GetUtcNow() });

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["assignment.assigneeId"], refused.Fields);
    }

    /// <summary>The voice says what happened. It is not the photo that the site wants to see after the work.</summary>
    [Fact]
    public async Task AVoiceDoesNotReplaceTheRequiredPhoto()
    {
        await RuleAsync(new { id = Guid.NewGuid(), stage = "HandIn", kind = "Evidence" });
        var technician = await SignInAsync("tech", Role.Technician);
        var recording = await SpokenAsync(Planner.Client);
        await CorrectAsync(Planner.Client, recording, "The tap drips.");
        var id = Made(await SuggestFromAsync("Recording", recording)).Id;
        await CompleteAsync(id);
        var work = WorkOf(await ApproveAsync(id, assignment: new { assigneeId = technician.Member }));
        await ActAsync(technician.Client, work, "start");

        var version = (await WorkAsync(work)).GetProperty("version").GetInt32();
        var refused = await technician.Client.PostAsync($"work-orders/{work}/submit", new { version, solution = "New seal." });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "field_rule.evidence_required"), refused.Refusal);
    }

    [Fact]
    public async Task ARuleForNewWorkHoldsForTheApprovalToo()
    {
        var condition = Guid.NewGuid();
        await RuleAsync(new { id = condition, stage = "Create", kind = "DocumentRead", subject = "Lockout" });
        var works = await CountAsync(Works);
        var id = await SuggestAsync();
        await CompleteAsync(id);

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "field_rule.document_required"), (await ApproveAsync(id)).Refusal);
        Assert.Equal(works, await CountAsync(Works));

        WorkOf(await ApproveAsync(id, proof: new { declared = new[] { condition } }));
    }

    /// <summary>A new label withdraws the one before it.</summary>
    private async Task<string> PrintLabelAsync(Guid asset)
    {
        var printed = await Admin.PostAsync($"assets/{asset}/labels", new { });
        Assert.True(printed.Status == HttpStatusCode.Created, $"label: {printed.Status} {printed.Body}");
        return TextOf(printed.Body, "code")!;
    }

    private async Task<IEnumerable<Guid>> FoundAsync(string text) =>
        (await ReadAsync(await SuggestAsync(text))).GetProperty("assets").EnumerateArray()
            .Select(asset => asset.GetProperty("id").GetGuid());

    private async Task RuleAsync(object condition)
    {
        var rules = $"work-types/{WorkType}/field-rules";
        var saved = await Admin.PutAsync($"{rules}/draft", new { version = 0, conditions = new[] { condition } });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await Admin.PostAsync(
            $"{rules}/publish", new { version = (await Admin.ReadAsync(rules)).GetProperty("version").GetInt32() });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
    }

    private async Task<Guid?> AssetOfAsync(Guid work) =>
        await Organization.ExecuteAsync("SELECT asset_id FROM org.work_orders WHERE id = $1", work) as Guid?;
}
