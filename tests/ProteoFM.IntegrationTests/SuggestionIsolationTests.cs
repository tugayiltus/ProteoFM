using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Who sees a suggestion and who decides it: two organizations, other sites, other roles.</summary>
[Collection(nameof(RunsAlone))]
public sealed class SuggestionIsolationTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    [Fact]
    public async Task AnotherOrganizationFindsNothing()
    {
        var picture = await UploadPhotoAsync(Planner.Client);
        var id = Made(await SuggestFromAsync("Picture", picture)).Id;
        var finding = await WriteFindingAsync();
        var stranger = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(stranger);
        var foreign = new OrganizationClient(browser, stranger);

        Assert.Equal(NotFound, (await foreign.GetAsync($"{Suggestions}/{id}")).Refusal);
        Assert.Equal(NotFound, (await foreign.GetAsync($"{Suggestions}/{id}/preview")).Refusal);
        Assert.Equal(NotFound, (await TryChangeAsync(id, foreign, ("categoryId", null))).Refusal);
        Assert.Equal(NotFound, (await ApproveAsync(id, foreign)).Refusal);
        Assert.Equal(NotFound, (await RejectAsync(id, foreign)).Refusal);
        Assert.Equal(NotFound, (await SuggestFromAsync("Finding", finding, foreign)).Refusal);
        Assert.Empty(ItemsOf(await foreign.ReadAsync(Suggestions)));
        Assert.Equal("Open", TextOf(await ReadAsync(id), "state"));
    }

    [Fact]
    public async Task TheAssetsOfAnotherOrganizationAreNoMatch()
    {
        var stranger = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(stranger);
        var foreign = new OrganizationClient(browser, stranger);
        var category = await foreign.PostAsync("asset-categories", new { code = "MACHINE", name = "Machines" });
        var asset = await foreign.PostAsync("assets", new
        {
            code = "PR-100",
            name = "Hydraulic press",
            categoryId = category.Id,
            facilityId = stranger.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);

        var read = await ReadAsync(await SuggestAsync("The hydraulic press PR-100 loses oil."));

        Assert.Empty(read.GetProperty("assets").EnumerateArray());
        Assert.Null(ValueOf(read, SuggestionFields.Asset));
    }

    [Theory]
    [InlineData(Role.Requester)]
    [InlineData(Role.Technician)]
    public async Task OnlyAPlannerWorksWithSuggestions(Role role)
    {
        var id = await SuggestAsync();
        var person = (await SignInAsync("person", role)).Client;

        Assert.Equal(Forbidden, (await TrySuggestAsync(person)).Refusal);
        Assert.Equal(Forbidden, (await person.GetAsync(Suggestions)).Refusal);
        Assert.Equal(Forbidden, (await person.GetAsync($"{Suggestions}/{id}")).Refusal);
        Assert.Equal(Forbidden, (await ApproveAsync(id, person)).Refusal);
        Assert.Equal(Forbidden, (await RejectAsync(id, person)).Refusal);
    }

    [Fact]
    public async Task APlannerOfAnotherSiteSeesNoSuggestionOfThisOne()
    {
        var id = await SuggestAsync();
        var site = await Admin.AddFacilityAsync("SITE-2");
        var other = await SignInAsync("other", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $3 WHERE tenant_id = $1 AND membership_id = $2",
            Organization.Id, other.Member, site);

        Assert.Equal(NotFound, (await other.Client.GetAsync($"{Suggestions}/{id}")).Refusal);
        Assert.Equal(NotFound, (await ApproveAsync(id, other.Client)).Refusal);
        Assert.Empty(ItemsOf(await other.Client.ReadAsync(Suggestions)));
        Assert.Equal(Forbidden, (await TrySuggestAsync(other.Client)).Refusal);
    }

    [Fact]
    public async Task ASensitiveSuggestionIsSeenByItsTeamOnlyAndStaysSensitive()
    {
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(Category, await CreateTeamAsync(Planner.Member))).Status);
        var id = await SuggestAsync();
        var other = await SignInAsync("other", Role.Planner);

        Assert.Equal(NotFound, (await other.Client.GetAsync($"{Suggestions}/{id}")).Refusal);
        Assert.Empty(ItemsOf(await other.Client.ReadAsync(Suggestions)));
        Assert.Equal(WrongTarget, (await TrySuggestAsync(other.Client)).Refusal);
        Assert.Equal(
            WrongTarget, (await TryChangeAsync(id, Planner.Client, ("categoryId", await AddCategoryAsync()))).Refusal);
    }

    /// <summary>The database holds the line when the program forgets it.</summary>
    [Fact]
    public async Task ADecisionIsNeverChangedInTheDatabase()
    {
        var id = await SuggestAsync();
        await RejectAsync(id);

        Assert.Equal(
            false,
            await Organization.ExecuteAsync(
                "SELECT has_any_column_privilege('proteofm_api', 'org.suggestion_decisions', 'UPDATE') "
                + "OR has_table_privilege('proteofm_api', 'org.suggestion_decisions', 'DELETE') "
                + "OR has_table_privilege('proteofm_worker', 'org.suggestion_decisions', 'INSERT')"));
    }
}
