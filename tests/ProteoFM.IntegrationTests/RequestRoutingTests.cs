using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class RequestRoutingTests(DatabaseFixture database) : RoutingTestBase(database)
{
    private static readonly (HttpStatusCode, string) Contradiction =
        (HttpStatusCode.Conflict, "request_routing.contradiction");

    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task ADraftChangesAndAPublishedVersionDoesNot()
    {
        var team = await CreateTeamAsync();
        var empty = await Admin.ReadAsync("request-routing");
        await PublishRulesAsync(Rule(new { categoryId = Category }, team, name: "Before"));

        await SaveRulesAsync(Rule(new { categoryId = Category }, team, name: "After"));

        var draft = await Admin.ReadAsync("request-routing");
        var published = await Admin.ReadAsync("request-routing/versions/1");
        Assert.Equal(0, empty.GetProperty("version").GetInt32());
        Assert.Equal("After", TextOf(draft.GetProperty("rules")[0], "name"));
        Assert.Equal(1, draft.GetProperty("publishedNumber").GetInt32());
        Assert.Equal("Before", TextOf(published.GetProperty("rules")[0], "name"));
        Assert.Equal(NotFound, (await Admin.GetAsync("request-routing/versions/2")).Refusal);
        Assert.Single(ItemsOf(await Admin.ReadAsync("request-routing/versions")));
    }

    [Fact]
    public async Task ContradictingRulesAreNotPublished()
    {
        Guid[] teams = [await CreateTeamAsync(), await CreateTeamAsync()];
        Guid[] rules = [Guid.NewGuid(), Guid.NewGuid()];
        await SaveRulesAsync(
            Rule(new { categoryId = Category }, teams[0], id: rules[0]),
            Rule(new { categoryId = Category }, teams[1], id: rules[1]),
            Rule(new { }, teams[0]));

        var refused = await PublishAsync();
        await SaveRulesAsync(
            Rule(new { categoryId = Category }, teams[0], id: rules[0]),
            Rule(new { categoryId = Category }, teams[1], id: rules[1], order: 2));

        Assert.Equal(Contradiction, refused.Refusal);
        Assert.Equal(rules.Select(rule => $"rules.{rule}").Order(), refused.Fields.Order());
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync()).Status);
    }

    [Fact]
    public async Task ARuleNamesOnlyWhatExistsAndMayDecide()
    {
        var team = await CreateTeamAsync();
        var form = Terminal();
        var service = await AddServiceAsync("Terminal fault", form.Definition);
        var place = await Admin.AddFacilityAsync("F-2");
        var technician = await Admin.AddMemberAsync("hand", Role.Technician);
        var wrong = Guid.NewGuid();
        var facility = Organization.FacilityId;
        var cases = new (string Field, object Rule)[]
        {
            ("facilityId", Rule(new { facilityId = wrong }, id: wrong)),
            ("categoryId", Rule(new { categoryId = wrong }, id: wrong)),
            ("definitionId", Rule(new { definitionId = wrong }, id: wrong)),
            ("departmentId", Rule(new { departmentId = wrong }, id: wrong)),
            ("assetId", Rule(new { assetId = wrong }, id: wrong)),
            ("assetId", Rule(new { facilityId = place, assetId = await AddAssetAsync("POS-1") }, id: wrong)),
            ("target", Rule(new { facilityId = place }, team, id: wrong)),
            ("target", Rule(new { }, wrong, id: wrong)),
            ("approvers", Rule(new { facilityId = facility }, approvers: [Approver(technician)], id: wrong)),

            // A text has no closed values, and an option belongs to its field.
            ("answers", Rule(
                new { definitionId = service, answers = new[] { new { fieldId = form.Device, yes = true } } }, id: wrong)),
            ("answers", Rule(
                new { definitionId = service, answers = new[] { new { fieldId = form.Fault, optionId = wrong } } }, id: wrong)),
        };

        foreach (var (field, rule) in cases)
        {
            Assert.Equal(HttpStatusCode.OK, (await SaveRulesAsync(rule)).Status);
            var refused = await PublishAsync();
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
            Assert.Equal([$"rules.{wrong}.{field}"], refused.Fields);
        }
    }

    [Fact]
    public async Task TwoPeopleWhoPublishAtTheSameMomentMakeOneVersion()
    {
        await SaveRulesAsync(Rule(new { categoryId = Category }, await CreateTeamAsync()));
        var version = await RoutingVersionAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 2).Select(
            _ => Admin.PostAsync("request-routing/publish", new { version })));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(VersionConflict, answers.Single(answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Single(ItemsOf(await Admin.ReadAsync("request-routing/versions")));
    }

    [Theory]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task OnlyTheOrganizationWritesTheRules(Role role)
    {
        await PublishRulesAsync(Rule(new { categoryId = Category }, await CreateTeamAsync()));
        var person = (await SignInAsync("other", role)).Client;

        Answer[] refused =
        [
            await person.GetAsync("request-routing"),
            await person.PutAsync("request-routing", new { rules = Array.Empty<object>(), version = 2 }),
            await person.PostAsync("request-routing/publish", new { version = 2 }),
            await person.GetAsync("request-routing/versions"),
            await person.GetAsync("request-routing/versions/1"),
        ];

        Assert.All(refused, answer => Assert.Equal(Forbidden, answer.Refusal));
    }
}
