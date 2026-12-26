using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The order of the categories, and who handles the sensitive ones.</summary>
public sealed class CategoryTreeTests(DatabaseFixture database) : CatalogTestBase(database)
{
    private const string NotSupported = "not_supported";
    private const int Deepest = 5;
    private static readonly (HttpStatusCode, string) WrongParent =
        (HttpStatusCode.Conflict, "request_category.wrong_parent");

    [Fact]
    public async Task TheTreeHasNoCircleAndAnEnd()
    {
        List<Guid> levels = [Category];
        for (var level = 1; level < Deepest; level++)
        {
            levels.Add(await AddCategoryAsync($"Level {level}"));
            Assert.Equal(HttpStatusCode.OK, (await PlaceAsync(levels[level], levels[level - 1])).Status);
        }

        var below = await AddCategoryAsync("Too deep");
        Assert.Equal(WrongParent, (await PlaceAsync(below, levels[^1])).Refusal);
        Assert.Equal(WrongParent, (await PlaceAsync(Category, levels[^1])).Refusal);
        Assert.Equal(WrongParent, (await PlaceAsync(Category, Category)).Refusal);
        Assert.Equal(NotSupported, CodeOf(await PlaceAsync(below, Guid.NewGuid()), "parentId"));

        // The levels below a category move with it.
        Assert.Equal(WrongParent, (await PlaceAsync(Category, below)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await PlaceAsync(levels[1], null)).Status);
        Assert.Equal(HttpStatusCode.OK, (await PlaceAsync(Category, below)).Status);
    }

    [Fact]
    public async Task TwoCategoriesDoNotGoBelowEachOtherAtTheSameMoment()
    {
        var other = await AddCategoryAsync("Cleaning");

        var placed = await Task.WhenAll(PlaceAsync(Category, other), PlaceAsync(other, Category));

        Assert.Single(placed, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(WrongParent, Assert.Single(placed, answer => answer.Status != HttpStatusCode.OK).Refusal);
    }

    [Fact]
    public async Task OnlyTheFirstOfTwoChangesCounts()
    {
        var version = (await Admin.ReadAsync($"request-categories/{Category}/placement")).GetProperty("version").GetInt32();

        var placed = await Task.WhenAll(PlaceAsync(Category, null, version), PlaceAsync(Category, null, version));

        Assert.Single(placed, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(VersionConflict, Assert.Single(placed, answer => answer.Status != HttpStatusCode.OK).Refusal);
    }

    [Fact]
    public async Task ThePortalGetsTheCategoriesInTheirOrderWithTheOnesAbove()
    {
        var top = await AddCategoryAsync("Building");
        var second = await AddCategoryAsync("Cleaning");
        await AddCategoryAsync("Nothing to offer");
        await PlaceAsync(Category, top, position: 2);
        await PlaceAsync(second, top, position: 1);
        await AddServiceAsync("Terminal fault", Terminal().Definition);
        await AddServiceAsync("Window", Terminal().Definition, second);

        var names = (await CatalogAsync(Requester.Client)).GetProperty("categories").EnumerateArray()
            .Select(row => TextOf(row, "name")).ToList();

        Assert.Equal(["Building", "Cleaning", "Technical support"], names.Order(StringComparer.Ordinal));
        Assert.True(names.IndexOf("Cleaning") < names.IndexOf("Technical support"));
    }

    [Fact]
    public async Task ASensitiveCategoryNamesItsTeamsAndStaysSensitive()
    {
        var team = await CreateTeamAsync(Requester.Member);

        Assert.NotNull(CodeOf(await MakeSensitiveAsync(Category), "teamIds"));
        Assert.Equal(NotSupported, CodeOf(await MakeSensitiveAsync(Category, Guid.NewGuid()), "teamIds"));
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, team)).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "request_category.stays_sensitive"), (await PlaceAsync(Category, null)).Refusal);
    }

    [Fact]
    public async Task OnlyTheWholeOrganizationChangesWhoReadsSensitiveRequests()
    {
        var local = await SignInAsync("local", Role.FacilityAdmin);
        var free = await CreateTeamAsync(Requester.Member);
        var closed = await CreateTeamAsync(Requester.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, closed)).Status);

        Assert.Equal(HttpStatusCode.OK, (await JoinAsync(free)).Status);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await JoinAsync(closed)).Refusal);

        async Task<Answer> JoinAsync(Guid team) => await local.Client.PutAsync($"teams/{team}/members", new
        {
            version = (int)(await Organization.ExecuteAsync("SELECT version FROM org.teams WHERE id = $1", team))!,
            memberIds = new[] { local.Member },
        });
    }

    [Fact]
    public async Task ADescriptionWithAZeroCharacterIsRefused()
    {
        var refused = await PlaceAsync(Category, null, description: "Zero\0");

        Assert.NotNull(CodeOf(refused, "description"));
    }

    private async Task<Answer> PlaceAsync(
        Guid category, Guid? parent, int? version = null, int position = 0, string? description = null) =>
        await Admin.PutAsync($"request-categories/{category}/placement", new
        {
            version = version
                ?? (await Admin.ReadAsync($"request-categories/{category}/placement")).GetProperty("version").GetInt32(),
            parentId = parent,
            position,
            description,
            icon = (string?)null,
            isSensitive = false,
            teamIds = Array.Empty<Guid>(),
        });
}
