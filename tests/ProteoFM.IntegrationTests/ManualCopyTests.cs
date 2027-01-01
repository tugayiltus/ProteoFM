using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A person copies chosen steps of a manual into a draft (A30, ADR-0086). Nothing else changes.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ManualCopyTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : ManualTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    private static readonly (HttpStatusCode, string) Copied = (HttpStatusCode.Conflict, "manual_suggestion.copied");

    [Fact]
    public async Task ChosenStepsMakeANewDraftWithTheirSources()
    {
        var manual = await AddReadyManualAsync(("edition", "Rev. C"));
        var suggestion = await SuggestedAsync("First", "Second", "Third");

        var copied = await TryCopyAsync(suggestion, labels: ["First", "Third"]);

        Assert.Equal(HttpStatusCode.OK, copied.Status);
        var procedure = copied.Body.GetProperty("procedureId").GetGuid();
        var draft = await Admin.ReadAsync($"procedures/{procedure}/draft");
        Assert.Empty(draft.GetProperty("faults").EnumerateArray());
        var section = Assert.Single(draft.GetProperty("definition").GetProperty("sections").EnumerateArray());
        Assert.Equal("Service manual (Rev. C)", TextOf(section, "title"));
        Assert.Equal(["First", "Third"], Labels(section.GetProperty("fields")));

        var sources = await SourcesAsync(procedure);
        Assert.Equal(["First", "Third"], Labels(sources.GetProperty("steps")));
        var first = sources.GetProperty("steps")[0];
        Assert.Equal(manual, first.GetProperty("manualId").GetGuid());
        Assert.Equal((1, "First."), (first.GetProperty("page").GetInt32(), TextOf(first, "quote")));
        Assert.False(first.GetProperty("isQuoteChecked").GetBoolean());
        Assert.Equal("Rev. C", TextOf(Assert.Single(sources.GetProperty("manuals").EnumerateArray()), "edition"));

        Assert.Equal(JsonValueKind.Null, (await Admin.ReadAsync($"procedures/{procedure}")).GetProperty("publishedNumber").ValueKind);
        var read = await Admin.ReadAsync($"{StepSuggestions}/{TextOf(suggestion, "id")}");
        Assert.Equal(procedure, read.GetProperty("procedureId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await TryPublishAsync(procedure)).Status);
    }

    /// <summary>A30: a published procedure does not change by itself.</summary>
    [Fact]
    public async Task AnOpenDraftGetsTheStepsAndThePublishedVersionStays()
    {
        await AddReadyManualAsync();
        var procedure = await PublishedAsync();
        var before = (await Admin.ReadAsync($"procedures/{procedure}/versions/1")).ToString();

        Assert.Equal(procedure, await CopyAsync(await SuggestedAsync("First"), procedure));

        var sections = (await Admin.ReadAsync($"procedures/{procedure}/draft")).GetProperty("definition").GetProperty("sections");
        Assert.Equal(2, sections.GetArrayLength());
        Assert.Equal(["First"], Labels(sections[1].GetProperty("fields")));
        Assert.Equal(before, (await Admin.ReadAsync($"procedures/{procedure}/versions/1")).ToString());
        Assert.Equal(1, (await Admin.ReadAsync($"procedures/{procedure}")).GetProperty("publishedNumber").GetInt32());
        Assert.Equal(["First"], Labels((await SourcesAsync(procedure)).GetProperty("steps")));
    }

    [Fact]
    public async Task TheSourceStaysWithACopyAndLeavesWithItsField()
    {
        await AddReadyManualAsync();
        var procedure = await CopyAsync(await SuggestedAsync("First"));
        var copy = await Admin.PostAsync($"procedures/{procedure}/copy", new { code = "P-COPY", title = "Copy" });
        Assert.Equal(["First"], Labels((await SourcesAsync(copy.Id)).GetProperty("steps")));

        await Admin.PutAsync($"procedures/{procedure}/draft", new
        {
            version = await DraftVersionAsync(procedure),
            definition = new { sections = Array.Empty<object>() },
        });

        var sources = await SourcesAsync(procedure);
        Assert.Empty(sources.GetProperty("steps").EnumerateArray());
        Assert.Empty(sources.GetProperty("manuals").EnumerateArray());
    }

    /// <summary>The manual ends between the suggestion and the copy.</summary>
    [Theory]
    [InlineData("withdrawn")]
    [InlineData("replaced")]
    [InlineData("over")]
    public async Task AManualThatEndedMeanwhileGivesNoStep(string end)
    {
        var manual = await AddReadyManualAsync(("endsOn", Day(5)));
        var suggestion = await SuggestedAsync("First");
        switch (end)
        {
            case "withdrawn":
                await WithdrawAsync(manual);
                break;
            case "replaced":
                await ReplaceAsync(manual, "2.0");
                break;
            default:
                await Organization.ExecuteAsync("UPDATE org.manuals SET ends_on = $2 WHERE id = $1", manual, Day(-2));
                break;
        }

        Assert.Equal(NotInForce, (await TryCopyAsync(suggestion)).Refusal);
        Assert.Equal(0, await CountAsync("org.procedures"));
        Assert.Equal(0, await CountAsync("org.procedure_sources"));
    }

    [Fact]
    public async Task AnAssetThatGotAnotherModelMeanwhileGetsNoStep()
    {
        await AddReadyManualAsync();
        var suggestion = await SuggestedAsync("First");
        await Organization.ExecuteAsync(
            "UPDATE org.assets SET model = 'PX-201' WHERE id = $1", suggestion.GetProperty("assetId").GetGuid());

        Assert.Equal((HttpStatusCode.Conflict, "manual.none_fits"), (await TryCopyAsync(suggestion)).Refusal);
    }

    [Fact]
    public async Task TwoPersonsWhoCopyAtOnceMakeOneProcedure()
    {
        await AddReadyManualAsync();
        var suggestion = await SuggestedAsync("First");
        var second = (await SignInAsync("second", Role.OrgAdmin)).Client;

        var answers = await Task.WhenAll(TryCopyAsync(suggestion), TryCopyAsync(suggestion, person: second));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(Copied, Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Equal(1, await CountAsync("org.procedures"));
        Assert.Equal(Copied, (await TryCopyAsync(suggestion)).Refusal);
    }

    [Fact]
    public async Task OnlyAnAnsweredSuggestionAndItsOwnStepsAreCopied()
    {
        await AddReadyManualAsync();
        await TurnStepsOnAsync();
        var asked = await TryAskAsync(await AddMachineAsync());
        var body = new { version = 1, stepIds = new[] { Guid.NewGuid() }, code = "P-1", title = "Pump" };
        Assert.Equal(
            (HttpStatusCode.Conflict, "manual_suggestion.not_ready"),
            (await Admin.PostAsync($"{StepSuggestions}/{asked.Id}/copy", body)).Refusal);

        var suggestion = await SuggestedAsync("First");
        var path = $"{StepSuggestions}/{TextOf(suggestion, "id")}/copy";
        var version = suggestion.GetProperty("version").GetInt32();
        Assert.Equal(["stepIds"], (await Admin.PostAsync(path, new { body.stepIds, version, body.code, body.title })).Fields);
        Assert.Equal(
            ["code", "stepIds", "title"],
            (await Admin.PostAsync(path, new { version, stepIds = Array.Empty<Guid>() })).Fields.Order());
        Assert.Equal(OldVersion, (await Admin.PostAsync(path, body)).Refusal);
    }

    [Fact]
    public async Task ADraftThatSomebodyChangedOrArchivedGetsNothing()
    {
        await AddReadyManualAsync();
        var procedure = await PublishedAsync();
        var suggestion = await SuggestedAsync("First");
        var old = await Admin.PostAsync($"{StepSuggestions}/{TextOf(suggestion, "id")}/copy", new
        {
            version = suggestion.GetProperty("version").GetInt32(),
            stepIds = IdsOf(suggestion.GetProperty("steps")),
            procedureId = procedure,
            procedureVersion = 1,
        });
        Assert.Equal(OldVersion, old.Refusal);

        await ArchiveAsync(procedure);
        Assert.Equal(Archived, (await TryCopyAsync(suggestion, procedure)).Refusal);
        Assert.Equal(0, await CountAsync("org.procedure_sources"));
    }

    /// <summary>A planner asks for steps. The library is written by whoever keeps the lists of the whole organization.</summary>
    [Fact]
    public async Task OnlyWhoWritesTheLibraryCopies()
    {
        await AddReadyManualAsync();
        var suggestion = await SuggestedAsync("First");

        Assert.Equal(Forbidden, (await TryCopyAsync(suggestion, person: Planner.Client)).Refusal);

        var procedure = await CopyAsync(suggestion);
        Assert.Equal(Forbidden, (await Planner.Client.GetAsync($"procedures/{procedure}/manual-sources")).Refusal);
        var stranger = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(stranger);
        var other = new OrganizationClient(browser, stranger);
        Assert.Equal(NotFound, (await TryCopyAsync(suggestion, person: other)).Refusal);
        Assert.Equal(NotFound, (await other.GetAsync($"procedures/{procedure}/manual-sources")).Refusal);
    }

    private static IEnumerable<string?> Labels(JsonElement rows) => rows.EnumerateArray().Select(row => TextOf(row, "label"));
}
