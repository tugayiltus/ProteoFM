using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Only the decision of a person makes work out of a suggestion (I3-T, ADR-0080).</summary>
[Collection(nameof(RunsAlone))]
public sealed class SuggestionTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    [Fact]
    public async Task ATextBecomesADraftThatSaysWhereEachFieldComesFrom()
    {
        var works = await CountAsync(Works);
        var made = await ReadAsync(await SuggestAsync());

        Assert.Equal(SuggestionFields.All, made.GetProperty("fields").EnumerateArray().Select(field => TextOf(field, "name")));
        Assert.Equal(("Open", "Off", 1), (TextOf(made, "state"), TextOf(made, "draft"), made.GetProperty("version").GetInt32()));
        Assert.Equal((Leak, 1, true), (
            TextOf(made.GetProperty("source"), "text"), made.GetProperty("source").GetProperty("version").GetInt32(),
            made.GetProperty("source").GetProperty("isCurrent").GetBoolean()));
        var title = FieldOf(made, SuggestionFields.Title);
        Assert.Equal(
            ("Water is leaking under the sink.", "text", "Source", 0.5),
            (TextOf(title, "value"), TextOf(title, "sourceField"), TextOf(title, "by"), title.GetProperty("confidence").GetDouble()));
        Assert.Equal(Leak, ValueOf(made, SuggestionFields.Symptom));
        Assert.Equal($"{Category}", ValueOf(made, SuggestionFields.Category));
        Assert.Equal([SuggestionFields.WorkType, SuggestionFields.Priority], Names(made, "missing"));
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task ARejectedSuggestionMakesNoWorkAndCannotBeApprovedAnyMore()
    {
        var works = await CountAsync(Works);
        var id = await SuggestAsync();
        await CompleteAsync(id);

        var rejected = await RejectAsync(id);

        Assert.Equal((HttpStatusCode.OK, "Rejected"), (rejected.Status, TextOf(rejected.Body, "state")));
        var decision = rejected.Body.GetProperty("decision");
        Assert.False(decision.GetProperty("isApproved").GetBoolean());
        Assert.Equal("Nothing is wrong there.", TextOf(decision, "reason"));
        Assert.Equal(JsonValueKind.Null, decision.GetProperty("workOrder").ValueKind);
        Assert.Equal(Decided, (await ApproveAsync(id)).Refusal);
        Assert.Equal(Decided, (await RejectAsync(id)).Refusal);
        Assert.Equal(Decided, (await TryChangeAsync(id, Planner.Client, ("title", "Later"))).Refusal);
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task AnApprovalMakesOpenWorkThatNobodyHas()
    {
        var id = await SuggestAsync();
        await CompleteAsync(id);
        await ChangeAsync(id, ("steps", "Close the valve."), ("estimateMinutes", 30));

        var approved = await ApproveAsync(id);

        var work = await WorkAsync(WorkOf(approved));
        Assert.Equal("Approved", TextOf(approved.Body, "state"));
        Assert.False(approved.Body.GetProperty("decision").GetProperty("isExistingWork").GetBoolean());
        Assert.Equal(
            ("Open", "High", "Water is leaking under the sink.", $"{Leak}\n\nClose the valve."),
            (TextOf(work, "status"), TextOf(work, "priority"), TextOf(work, "title"), TextOf(work, "description")));
        Assert.Equal(
            0L,
            await Organization.ExecuteAsync(
                "SELECT count(*) FROM org.work_orders WHERE id = $1 AND (assignee_id IS NOT NULL OR team_id IS NOT NULL)",
                WorkOf(approved)));
        Assert.Equal(0L, await CountAsync("org.bookings"));
    }

    [Fact]
    public async Task TheRecordShowsWhatAPersonChanged()
    {
        var id = await SuggestAsync();
        await CompleteAsync(id);
        var changed = await ChangeAsync(id, ("title", "Sink leaks"));

        var title = FieldOf(changed, SuggestionFields.Title);
        Assert.Equal(
            ("Sink leaks", "Water is leaking under the sink.", "Person", 1.0, true),
            (TextOf(title, "value"), TextOf(title, "proposed"), TextOf(title, "by"),
                title.GetProperty("confidence").GetDouble(), title.GetProperty("isChanged").GetBoolean()));
        Assert.False(FieldOf(changed, SuggestionFields.Summary).GetProperty("isChanged").GetBoolean());
        var decision = (await ApproveAsync(id)).Body.GetProperty("decision");
        Assert.Equal(
            [SuggestionFields.Title, SuggestionFields.WorkType, SuggestionFields.Priority], Names(decision, "changes"));
    }

    [Fact]
    public async Task WhatIsMissingIsNamedAndNothingIsMade()
    {
        var works = await CountAsync(Works);
        var id = await SuggestAsync();

        var refused = await ApproveAsync(id);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(
            [SuggestionFields.Priority, SuggestionFields.WorkType], refused.Fields.Order(StringComparer.Ordinal));
        Assert.Equal("Open", TextOf(await ReadAsync(id), "state"));
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task TwoApprovalsAtTheSameTimeMakeOneWork()
    {
        var works = await CountAsync(Works);
        var id = await SuggestAsync();
        await CompleteAsync(id);
        var version = await VersionOfAsync(id);

        var answers = await Task.WhenAll(
            ApproveAsync(id, version: version), ApproveAsync(id, Admin, version: version));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(Decided, answers.Single(answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Equal(works + 1, await CountAsync(Works));
    }

    [Fact]
    public async Task ARepeatedApprovalWithTheSameKeyMakesOneWork()
    {
        var works = await CountAsync(Works);
        var id = await SuggestAsync();
        await CompleteAsync(id);
        var version = await VersionOfAsync(id);

        WorkOf(await ApproveAsync(id, version: version, key: "approve-once"));
        var again = await ApproveAsync(id, version: version, key: "approve-once");

        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.Equal(works + 1, await CountAsync(Works));
    }

    [Fact]
    public async Task AnApprovalNeedsTheVersionThatThePersonSaw()
    {
        var id = await SuggestAsync();
        var seen = await VersionOfAsync(id);
        await CompleteAsync(id);

        Assert.Equal(OldVersion, (await ApproveAsync(id, version: seen)).Refusal);
    }

    [Fact]
    public async Task ARightThatWasTakenAwayMeanwhileStopsTheApproval()
    {
        var works = await CountAsync(Works);
        var id = await SuggestAsync();
        await CompleteAsync(id);
        var version = await VersionOfAsync(id);
        await Organization.ExecuteAsync(
            "DELETE FROM identity.role_assignments WHERE tenant_id = $1 AND membership_id = $2", Organization.Id, Planner.Member);
        await Organization.GrantAsync(Planner.Member, Organization.FacilityId, Role.Technician);

        Assert.Equal(Forbidden, (await ApproveAsync(id, version: version)).Refusal);
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task ALimitByTypeOfWorkHoldsForTheApprovalToo()
    {
        var works = await CountAsync(Works);
        var id = await SuggestAsync();
        await CompleteAsync(id);
        var version = await VersionOfAsync(id);
        await LimitToAsync(Planner.Member, "preventive");

        Assert.Equal(NotFound, (await ApproveAsync(id, version: version)).Refusal);
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task AChangedTranscriptNeedsANewSuggestion()
    {
        var works = await CountAsync(Works);
        var recording = await SpokenAsync(Planner.Client);
        await CorrectAsync(Planner.Client, recording, "The tap drips.");
        var id = Made(await SuggestFromAsync("Recording", recording)).Id;
        await CompleteAsync(id);
        await CorrectAsync(Planner.Client, recording, "The pipe burst.");

        Assert.Equal(SourceChanged, (await ApproveAsync(id)).Refusal);
        var read = await ReadAsync(id);
        Assert.False(read.GetProperty("source").GetProperty("isCurrent").GetBoolean());
        Assert.Equal("The tap drips.", TextOf(read.GetProperty("source"), "text"));
        Assert.Equal(works, await CountAsync(Works));
        Assert.Equal(HttpStatusCode.OK, (await RejectAsync(id)).Status);
    }

    [Fact]
    public async Task ARecordingMakesOneWorkByEitherWay()
    {
        var works = await CountAsync(Works);
        var recording = await SpokenAsync(Planner.Client);
        await CorrectAsync(Planner.Client, recording, "The tap drips.");
        var first = Made(await SuggestFromAsync("Recording", recording)).Id;
        var second = Made(await SuggestFromAsync("Recording", recording)).Id;
        await CompleteAsync(first);
        await CompleteAsync(second);
        Assert.Equal("transcript", TextOf(FieldOf(await ReadAsync(first), "summary"), "sourceField"));

        var work = WorkOf(await ApproveAsync(first));
        var led = await ApproveAsync(second);

        Assert.Equal(work, WorkOf(led));
        Assert.True(led.Body.GetProperty("decision").GetProperty("isExistingWork").GetBoolean());
        Assert.Equal(
            Confirmed,
            (await ConfirmAsync(Planner.Client, recording, version: 3, "The tap drips.", "confirm-late")).Refusal);
        Assert.Equal(works + 1, await CountAsync(Works));
        Assert.Equal(recording, (await Planner.Client.ReadAsync($"work-orders/{work}/transcript")).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task APictureGoesWithItsWork()
    {
        var picture = await UploadPhotoAsync(Planner.Client);
        var id = Made(await SuggestFromAsync("Picture", picture, text: "Look at the pipe.")).Id;
        await CompleteAsync(id);
        Assert.Equal(NotFound, (await SuggestFromAsync("Picture", picture)).Refusal);

        var work = WorkOf(await ApproveAsync(id));

        Assert.Equal(
            1L,
            await Organization.ExecuteAsync(
                "SELECT count(*) FROM org.files WHERE id = $1 AND work_order_id = $2 AND purpose = 'Request'", picture, work));
    }

    [Fact]
    public async Task APictureOfSomebodyElseIsNoSource()
    {
        var other = await SignInAsync("other", Role.Planner);
        var picture = await UploadPhotoAsync(other.Client);
        var recording = await SpokenAsync(other.Client);

        Assert.Equal(NotFound, (await SuggestFromAsync("Picture", picture)).Refusal);
        Assert.Equal(NotFound, (await SuggestFromAsync("Recording", recording)).Refusal);
        Assert.Equal(NotFound, (await SuggestFromAsync("Finding", Guid.NewGuid())).Refusal);
        Assert.Equal(NotFound, (await SuggestFromAsync("Measurement", Guid.NewGuid())).Refusal);
    }

    [Fact]
    public async Task TheListShowsWhatWaitsForADecision()
    {
        var open = await SuggestAsync("The door sticks.");
        var closed = await SuggestAsync("The lamp is dark.");
        await RejectAsync(closed);

        var listed = await Planner.Client.ReadAsync($"{Suggestions}?state=Open");

        var row = Assert.Single(ItemsOf(listed));
        Assert.Equal((open, "The door sticks."), (row.GetProperty("id").GetGuid(), TextOf(row, "title")));
        Assert.Equal(2, ItemsOf(await Planner.Client.ReadAsync(Suggestions)).Count);
    }

    [Theory]
    [InlineData("title", 201, "too_long")]
    [InlineData("symptom", 4001, "too_long")]
    [InlineData("steps", 4000, "too_long")]
    public async Task ATextThatDoesNotFitIntoWorkIsRefused(string field, int length, string code)
    {
        var id = await SuggestAsync();

        var refused = await TryChangeAsync(id, Planner.Client, (field, new string('a', length)));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(code, refused.Body.GetProperty("errors").GetProperty(field)[0].GetString());
    }

    [Fact]
    public async Task AnAssetOfAnotherSiteAndAnUnknownDepartmentAreRefused()
    {
        var site = await Admin.AddFacilityAsync("SITE-2");
        var foreign = await AddAssetAsync("X-100", "Lift", site);
        var id = await SuggestAsync();

        Assert.Equal(WrongTarget, (await TryChangeAsync(id, Planner.Client, ("assetId", foreign))).Refusal);
        Assert.Equal(WrongTarget, (await TryChangeAsync(id, Planner.Client, ("departmentId", Guid.NewGuid()))).Refusal);
        Assert.Equal(WrongTarget, (await TryChangeAsync(id, Planner.Client, ("workTypeId", Guid.NewGuid()))).Refusal);
        Assert.Equal(WrongTarget, (await TryChangeAsync(id, Planner.Client, ("categoryId", Guid.NewGuid()))).Refusal);
        Assert.Equal(WrongTarget, (await TrySuggestAsync(Planner.Client, asset: foreign)).Refusal);
    }

    private static IEnumerable<string?> Names(JsonElement row, string list) =>
        row.GetProperty(list).EnumerateArray().Select(name => name.GetString());
}
