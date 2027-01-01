using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;

namespace ProteoFM.IntegrationTests;

/// <summary>Work can become sensitive at any moment. What came from it stays inside then, and it is never a ground.</summary>
[Collection(nameof(RunsAlone))]
public sealed class SuggestionOriginTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    private const string Hidden = "Hidden solution.";
    private const string Known = "Replaced the seal.";

    [Fact]
    public async Task WordsOfAFindingStayInsideWhenItsWorkBecameSensitiveAfterTheRequest()
    {
        await TurnOnAsync();
        var work = await SaveWorkAsync();
        var id = await WaitingAsync(work);
        await HideAsync(work);

        await DeliverAsync();

        Assert.Empty(Drafter.Calls);
        Assert.Equal("Withheld", TextOf(await ReadAsync(id), "draft"));
    }

    [Fact]
    public async Task ADraftIsNotStoredWhenTheWorkBecameSensitiveDuringTheCall()
    {
        await TurnOnAsync();
        var work = await SaveWorkAsync();
        var id = await WaitingAsync(work);
        var before = await ReadAsync(id);
        Drafter.Answer = _ => Drafted((SuggestionFields.Title, "From the server"), (SuggestionFields.Steps, "Close the valve."));
        Drafter.Meanwhile = () => HideAsync(work);

        await DeliverAsync();

        Assert.Single(Drafter.Calls);
        var after = await ReadAsync(id);
        Assert.Equal(("Withheld", 1), (TextOf(after, "draft"), after.GetProperty("version").GetInt32()));
        Assert.Equal(before.GetProperty("fields").GetRawText(), after.GetProperty("fields").GetRawText());
    }

    /// <summary>The same finding is drafted as long as its work is open.</summary>
    [Fact]
    public async Task WordsOfAFindingOfOpenWorkLeave()
    {
        await TurnOnAsync();
        Drafter.Answer = _ => Drafted((SuggestionFields.Steps, "Close the valve."));
        var id = await WaitingAsync(await SaveWorkAsync());

        await DeliverAsync();

        Assert.Single(Drafter.Calls);
        Assert.Equal("Done", TextOf(await ReadAsync(id), "draft"));
    }

    /// <summary>The planner handles the category and the server may get sensitive text, but others read the draft too.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SensitiveWorkIsNoGroundAlsoWhenSensitiveTextMayLeave(bool isSuggestionSensitive)
    {
        await TurnOnAsync(("sendsSensitive", true));
        var asset = await AddAssetAsync("PR-100", "Hydraulic press");
        var open = await SolvedAsync(asset, Known);
        var hidden = await SolvedAsync(asset, Hidden);
        var secret = await HideAsync(hidden);
        Drafter.Answer = _ => new DraftAnswer([new DraftedField(SuggestionFields.Steps, "Look at it.", 1)], [hidden, open]);

        var id = await SuggestAsync(category: isSuggestionSensitive ? secret : null, asset: asset);
        Assert.Equal(new[] { open }, await GroundsAsync(id, "offered_grounds"));
        await DeliverAsync();

        Assert.Equal(Known, Assert.Single(Assert.Single(Drafter.Calls).Question.Grounds).Text);
        Assert.Equal("Done", TextOf(await ReadAsync(id), "draft"));
        Assert.Equal(new[] { open }, await GroundsAsync(id, "cited_grounds"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AGroundThatBecameSensitiveAfterTheOfferIsNotSent(bool sendsSensitive)
    {
        await TurnOnAsync(("sendsSensitive", sendsSensitive));
        var asset = await AddAssetAsync("PR-100", "Hydraulic press");
        var work = await SolvedAsync(asset, Hidden);
        Drafter.Answer = _ => new DraftAnswer([new DraftedField(SuggestionFields.Steps, "Look at it.", 1)], [work]);
        var id = await SuggestAsync(asset: asset);
        Assert.Equal(new[] { work }, await GroundsAsync(id, "offered_grounds"));
        await HideAsync(work);

        await DeliverAsync();

        Assert.Empty(Assert.Single(Drafter.Calls).Question.Grounds);
        Assert.Equal("Done", TextOf(await ReadAsync(id), "draft"));
        Assert.Empty(await GroundsAsync(id, "cited_grounds"));
    }

    /// <summary>A suggestion from a finding of this work. Its own category is open and stays so.</summary>
    private async Task<Guid> WaitingAsync(Guid work)
    {
        var id = Made(await SuggestFromAsync("Finding", await WriteFindingAsync(work: work))).Id;
        Assert.Equal("Waiting", TextOf(await ReadAsync(id), "draft"));
        return id;
    }

    /// <summary>Moves work to a category that only the team of the planner handles.</summary>
    /// <returns>The category.</returns>
    private async Task<Guid> HideAsync(Guid work)
    {
        var secret = await AddCategoryAsync();
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(secret, await CreateTeamAsync(Planner.Member))).Status);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, secret);
        return secret;
    }

    private async Task<Guid[]> GroundsAsync(Guid id, string column) =>
        (Guid[])(await Organization.ExecuteAsync($"SELECT {column} FROM org.suggestions WHERE id = $1", id))!;
}
