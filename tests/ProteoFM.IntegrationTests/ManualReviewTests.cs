using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// A30-T: a draft from a document that is not in force any more is looked at before it is published (ADR-0086).
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class ManualReviewTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : ManualTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    private static readonly (HttpStatusCode, string) ReviewNeeded = (HttpStatusCode.Conflict, "procedure.review_needed");

    [Theory]
    [InlineData("withdrawn")]
    [InlineData("replaced")]
    [InlineData("replaced later")]
    [InlineData("over")]
    public async Task ADraftFromAnEndedManualIsPublishedOnlyAfterAReview(string end)
    {
        var manual = await AddReadyManualAsync(("endsOn", Day(20)));
        var procedure = await CopyAsync(await SuggestedAsync("First", "Second"));
        Assert.False((await SourcesAsync(procedure)).GetProperty("needsReview").GetBoolean());
        await EndAsync(manual, end);

        var marked = await SourcesAsync(procedure);
        Assert.True(marked.GetProperty("needsReview").GetBoolean());
        Assert.All(marked.GetProperty("steps").EnumerateArray(), step => Assert.True(step.GetProperty("needsReview").GetBoolean()));
        Assert.Equal(ReviewNeeded, (await TryPublishAsync(procedure)).Refusal);
        Assert.Equal(0, await CountAsync("org.procedure_versions"));

        var reviewed = await TryReviewAsync(procedure, manuals: manual);
        Assert.True(reviewed.Status == HttpStatusCode.OK, $"review: {reviewed.Status} {reviewed.Body}");
        Assert.False(reviewed.Body.GetProperty("needsReview").GetBoolean());
        Assert.Equal(["First", "Second"], reviewed.Body.GetProperty("steps").EnumerateArray().Select(step => TextOf(step, "label")));
        Assert.Equal(HttpStatusCode.OK, (await TryPublishAsync(procedure)).Status);
    }

    [Fact]
    public async Task AWithdrawalAfterTheReviewAsksForAnotherOne()
    {
        var manual = await AddReadyManualAsync();
        var procedure = await CopyAsync(await SuggestedAsync("First"));
        await ReplaceAsync(manual, "2.0");
        Assert.Equal(HttpStatusCode.OK, (await TryReviewAsync(procedure, manuals: manual)).Status);

        await WithdrawAsync(manual);

        Assert.Equal(ReviewNeeded, (await TryPublishAsync(procedure)).Refusal);
    }

    [Fact]
    public async Task AReviewNamesExactlyWhatThePersonLookedAt()
    {
        var manual = await AddReadyManualAsync();
        var other = await AddReadyManualAsync(("model", "PX-900"));
        var procedure = await CopyAsync(await SuggestedAsync("First"));
        Assert.Equal(OldVersion, (await TryReviewAsync(procedure, manuals: manual)).Refusal);
        await WithdrawAsync(manual);

        Assert.Equal(["manuals"], (await TryReviewAsync(procedure)).Fields);
        Assert.Equal(OldVersion, (await TryReviewAsync(procedure, manuals: [manual, other])).Refusal);
        Assert.Equal(OldVersion, (await Admin.PostAsync($"procedures/{procedure}/manual-review", new
        {
            version = await DraftVersionAsync(procedure),
            manuals = new[] { new { id = manual, version = 1 } },
        })).Refusal);
        Assert.Equal(ReviewNeeded, (await TryPublishAsync(procedure)).Refusal);
    }

    [Fact]
    public async Task ADraftWithoutItsStepsNeedsNoReview()
    {
        var manual = await AddReadyManualAsync();
        var procedure = await PublishedAsync();
        await CopyAsync(await SuggestedAsync("First"), procedure);
        await WithdrawAsync(manual);
        Assert.Equal(ReviewNeeded, (await TryPublishAsync(procedure)).Refusal);

        // The person takes the step out instead of confirming it.
        await PublishAsync(procedure, "Is the seal still dry?");

        Assert.Equal(2, (await Admin.ReadAsync($"procedures/{procedure}")).GetProperty("publishedNumber").GetInt32());
    }

    /// <summary>What is published stays as it is. The person gets a list.</summary>
    [Fact]
    public async Task PublishedProceduresAreListedAndStay()
    {
        var manual = await AddReadyManualAsync();
        var published = await CopyAsync(await SuggestedAsync("First"));
        Assert.Equal(HttpStatusCode.OK, (await TryPublishAsync(published)).Status);
        var before = (await Admin.ReadAsync($"procedures/{published}/versions/1")).ToString();
        var draft = await CopyAsync(await SuggestedAsync("Second"));
        await PublishedAsync();

        await WithdrawAsync(manual);

        var listed = (await Admin.ReadAsync($"{Manuals}/{manual}/procedures")).EnumerateArray()
            .ToDictionary(row => row.GetProperty("id").GetGuid());
        Assert.Equal(new[] { published, draft }.Order(), listed.Keys.Order());
        Assert.Equal(1, listed[published].GetProperty("publishedNumber").GetInt32());
        Assert.Equal(JsonValueKind.Null, listed[draft].GetProperty("publishedNumber").ValueKind);
        Assert.All(listed.Values, row => Assert.True(row.GetProperty("needsReview").GetBoolean()));
        Assert.Equal(before, (await Admin.ReadAsync($"procedures/{published}/versions/1")).ToString());
        Assert.True((await Admin.ReadAsync($"procedures/{published}")).GetProperty("isActive").GetBoolean());
    }

    /// <summary>Either the draft was published before the withdrawal, or it waits for a review.</summary>
    [Fact]
    public async Task APublicationAndAWithdrawalAtOnceNeverSkipTheReview()
    {
        var manual = await AddReadyManualAsync();
        var procedure = await CopyAsync(await SuggestedAsync("First"));

        var publishing = TryPublishAsync(procedure);
        var withdrawing = TryWithdrawAsync(manual);
        await Task.WhenAll(publishing, withdrawing);

        Assert.Equal(HttpStatusCode.OK, (await withdrawing).Status);
        var published = await publishing;
        if (published.Status != HttpStatusCode.OK)
        {
            Assert.Equal(ReviewNeeded, published.Refusal);
        }

        Assert.Equal(ReviewNeeded, (await TryPublishAsync(procedure)).Refusal);
    }

    [Fact]
    public async Task OnlyWhoPublishesReviewsAndSeesTheList()
    {
        var manual = await AddReadyManualAsync();
        var procedure = await CopyAsync(await SuggestedAsync("First"));
        await WithdrawAsync(manual);
        var stranger = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(stranger);
        var other = new OrganizationClient(browser, stranger);

        Assert.Equal(Forbidden, (await TryReviewAsync(procedure, Planner.Client, manual)).Refusal);
        Assert.Equal(Forbidden, (await Planner.Client.GetAsync($"{Manuals}/{manual}/procedures")).Refusal);
        Assert.Equal(NotFound, (await TryReviewAsync(procedure, other, manual)).Refusal);
        Assert.Equal(NotFound, (await other.GetAsync($"{Manuals}/{manual}/procedures")).Refusal);
        Assert.Equal(ReviewNeeded, (await TryPublishAsync(procedure)).Refusal);
    }

    private async Task EndAsync(Guid manual, string end)
    {
        switch (end)
        {
            case "withdrawn":
                await WithdrawAsync(manual);
                break;
            case "replaced":
                await ReplaceAsync(manual, "2.0");
                break;
            case "replaced later":
                await ReplaceAsync(manual, "2.0", startsIn: 10);
                break;
            default:
                await Organization.ExecuteAsync("UPDATE org.manuals SET ends_on = $2 WHERE id = $1", manual, Day(-2));
                break;
        }
    }
}
