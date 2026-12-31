using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Dashboards keep questions. Each reader gets the answers of their own rights.</summary>
public sealed class ReportBoardTests(DatabaseFixture database) : ReportTestBase(database)
{
    private const string Boards = "dashboards";
    private static readonly Guid Card = Guid.Parse("0198c000-0000-7000-8000-000000000001");
    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task ASharedDashboardDoesNotWidenWhatItsReaderSees()
    {
        var far = await AddSiteAsync("FAR");
        await AddWorkAsync(Organization.FacilityId, "Near");
        await AddWorkAsync(far, "Far one");
        await AddWorkAsync(far, "Far two");
        var reader = await AddPersonAsync("near", Role.Planner);
        var board = await CreateAsync(Admin, "All sites", nameof(Permission.ViewReports), CardOf("R01"));
        var closed = await CreateAsync(
            Admin, "Far site", nameof(Permission.ViewReports), CardOf("R01", filter: new { facilityId = far }));

        var own = await Admin.ReadAsync(PathOf(board));
        var theirs = await reader.ReadAsync(PathOf(board));

        Assert.Equal(3, ValueOf(own));
        Assert.Equal(1, ValueOf(theirs));
        Assert.DoesNotContain("Far", theirs.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(Forbidden, Of(await reader.GetAsync(PathOf(closed))));
        Assert.Equal(Forbidden, Of(await reader.GetAsync($"{PathOf(board)}?facilityId={far}")));
        var shown = await reader.ReadAsync($"{Boards}/{closed.Id}");
        Assert.False(shown.GetProperty("isOwn").GetBoolean());
        Assert.Equal("NoRight", Assert.Single(CardsOf(shown)).GetProperty("obstacle").GetString());
    }

    [Fact]
    public async Task ADashboardOpensOnlyForItsOwnerAndForTheRightThatItIsSharedWith()
    {
        var reader = await AddPersonAsync("planner", Role.Planner);
        var hidden = await CreateAsync(Admin, "Private", null, CardOf("R01"));
        var money = await CreateAsync(Admin, "Orders", nameof(Permission.ApprovePurchases), CardOf("R39"));
        var work = await CreateAsync(Admin, "Work", nameof(Permission.ViewWorkOrders), CardOf("R01"));

        var seen = (await reader.ReadAsync(Boards)).GetProperty("items").EnumerateArray();

        Assert.Equal([work.Id], seen.Select(row => row.GetProperty("id").GetGuid()));
        Assert.Equal(NotFound, Of(await reader.GetAsync($"{Boards}/{hidden.Id}")));
        Assert.Equal(NotFound, Of(await reader.GetAsync(PathOf(money))));
        // A shared one is still changed by its owner only.
        Assert.Equal(NotFound, Of(await reader.PutAsync(
            $"{Boards}/{work.Id}", new { version = 1, name = "Mine", cards = Array.Empty<object>() })));
        Assert.Equal(NotFound, Of(await reader.DeleteAsync($"{Boards}/{work.Id}?version=1")));
        // Nobody offers a dashboard to a circle that they do not belong to.
        var refused = await reader.PostAsync(
            Boards, new { name = "Up", sharedWith = nameof(Permission.ApprovePurchases), cards = Array.Empty<object>() });
        Assert.Equal((HttpStatusCode.BadRequest, "sharedWith"), (refused.Status, Assert.Single(refused.Fields)));
    }

    [Fact]
    public async Task ALostRightClosesTheCardsOfAnOwnDashboardAtOnce()
    {
        await AddWorkAsync(Organization.FacilityId);
        var person = await AddPersonAsync("planner", Role.Planner);
        var board = await CreateAsync(person, "Mine", null, CardOf("R01"));
        Assert.Equal(1, ValueOf(await person.ReadAsync(PathOf(board))));

        await ChangeRoleAsync("planner", Role.Technician);

        Assert.Equal(Forbidden, Of(await person.GetAsync(PathOf(board))));
        Assert.Equal(Forbidden, Of(await person.GetAsync(Boards)));
    }

    [Fact]
    public async Task TheFilterOfACardGoesAlongToTheDetail()
    {
        var far = await AddSiteAsync("FAR");
        await AddWorkAsync(Organization.FacilityId, "Near");
        await AddWorkAsync(far, "Far");
        var board = await CreateAsync(
            Admin, "Filtered", null,
            CardOf("R01", "Column", "Site", new { facilityId = Organization.FacilityId }, days: 7, comparesBefore: true));

        var card = await Admin.ReadAsync(PathOf(board));
        var filter = card.GetProperty("filter");
        var detail = await Admin.ReportAsync(
            "R01",
            $"&from={filter.GetProperty("from").GetString()}&to={filter.GetProperty("to").GetString()}"
            + $"&facilityId={filter.GetProperty("facilityId").GetString()}");
        var other = await Admin.ReadAsync($"{PathOf(board)}?facilityId={far}");

        Assert.Equal(
            6,
            DateOnly.Parse(filter.GetProperty("to").GetString()!, null).DayNumber
                - DateOnly.Parse(filter.GetProperty("from").GetString()!, null).DayNumber);
        Assert.Equal(ValueOf(card), detail.Value);
        Assert.Equal(["Near"], detail.Titles);
        Assert.Equal(0, Assert.Single(card.GetProperty("before").EnumerateArray()).GetProperty("value").GetDecimal());
        // The choice of the reader for the whole dashboard wins over the card.
        Assert.Equal(far, other.GetProperty("filter").GetProperty("facilityId").GetGuid());
        Assert.Equal(["Far"], NamesOf(other).Select(ReadReport.TitleOf));
    }

    [Fact]
    public async Task ACardOfASharedDashboardDoesNotNameATeamThatItsReaderMayNotSee()
    {
        var team = (await Admin.PostAsync(
            "teams", new { facilityId = await AddSiteAsync("FAR"), name = "Nightingale" })).Id;
        var reader = await AddPersonAsync("near", Role.Planner);
        var board = await CreateAsync(
            Admin, "Team", nameof(Permission.ViewReports), CardOf("R01", "Table", filter: new { teamId = team }));

        var (card, shown) = (await reader.ReadAsync(PathOf(board)), await reader.ReadAsync($"{Boards}/{board.Id}"));

        Assert.Empty(NamesOf(card));
        Assert.DoesNotContain("Nightingale", card.GetRawText() + shown.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACardThatMakesNoSenseIsRefused()
    {
        object[] cards =
        [
            CardOf("health_risk"), CardOf("R01", "Number", "Site"), CardOf("R01", "Line", "Site"), CardOf("R07", "Ring", "Site"),
            CardOf("R03", days: 7), CardOf("R34", filter: new { teamId = Guid.NewGuid() }),
        ];
        string[] fields =
        [
            "cards[0].reportId", "cards[0].shape", "cards[0].shape", "cards[0].shape", "cards[0].days", "cards[0].filter",
        ];

        for (var index = 0; index < cards.Length; index++)
        {
            var refused = await Admin.PostAsync(Boards, new { name = "Wrong", cards = new[] { cards[index] } });
            Assert.Equal((HttpStatusCode.BadRequest, fields[index]), (refused.Status, Assert.Single(refused.Fields)));
        }

        var twice = await Admin.PostAsync(Boards, new { name = "Twice", cards = new[] { CardOf("R01"), CardOf("R02") } });
        Assert.Equal(["cards"], twice.Fields);
    }

    [Fact]
    public async Task TheOrderOfTheCardsIsKeptAndAnOldVersionIsRefused()
    {
        var board = await CreateAsync(Admin, "Order", null, CardOf("R01"));
        object[] turned = [CardOf("R02", id: Guid.NewGuid()), CardOf("R01")];

        var changed = await Admin.PutAsync($"{Boards}/{board.Id}", new { version = 1, name = "Order", cards = turned });
        var late = await Admin.PutAsync($"{Boards}/{board.Id}", new { version = 1, name = "Late", cards = turned });
        var again = await Admin.PostAsync(Boards, new { name = "Order", cards = turned });

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal(
            ["R02", "R01"],
            CardsOf(changed.Body).Select(card => card.GetProperty("card").GetProperty("reportId").GetString()));
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), Of(late));
        Assert.Equal((HttpStatusCode.Conflict, "dashboard.name_taken"), Of(again));
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Boards}/{board.Id}?version=2")).Status);
        Assert.Equal(NotFound, Of(await Admin.GetAsync($"{Boards}/{board.Id}")));
    }

    private static object CardOf(
        string reportId, string shape = "Number", string? dimension = null, object? filter = null, int? days = null,
        bool comparesBefore = false, Guid? id = null) =>
        new
        {
            id = id ?? Card,
            reportId,
            shape,
            measure = "Value",
            dimension,
            size = "Small",
            color = "Accent",
            refreshMinutes = 5,
            target = 10,
            isTargetLimit = false,
            filter = filter ?? new { },
            days,
            comparesBefore,
        };

    private static async Task<Answer> CreateAsync(
        OrganizationClient person, string name, string? sharedWith, params object[] cards)
    {
        var created = await person.PostAsync(Boards, new { name, sharedWith, cards });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created;
    }

    private static string PathOf(Answer board) => $"{Boards}/{board.Id}/cards/{Card}";

    private static decimal ValueOf(JsonElement card) =>
        Assert.Single(card.GetProperty("result").GetProperty("totals").EnumerateArray()).GetProperty("value").GetDecimal();

    private static IEnumerable<string?> NamesOf(JsonElement card) =>
        card.GetProperty("result").GetProperty("rows").GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("name").GetString());

    private static JsonElement.ArrayEnumerator CardsOf(JsonElement board) => board.GetProperty("cards").EnumerateArray();
}
