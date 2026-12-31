using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A27: which fields may come in, whom they reach and who may look (ADR-0081).</summary>
public sealed class OutsidePeopleAccessTests(DatabaseFixture database) : OutsidePeopleTestBase(database)
{
    private static readonly string[] PeopleScope = ["SendPeople"];
    private static readonly (HttpStatusCode, string) MissingScope = (HttpStatusCode.Forbidden, "integration.scope_missing");
    private static readonly (HttpStatusCode, string) Matched = (HttpStatusCode.Conflict, "integration.person_matched");
    private static readonly (HttpStatusCode, string) Unreadable = (HttpStatusCode.BadRequest, "request.invalid");

    [Fact]
    public async Task AFieldThatPlanningDoesNotNeedIsRefusedAndKeptNowhere()
    {
        var key = await ConnectWithPersonAsync();
        var (startsAt, endsAt) = (At(Tomorrow, 0), At(Tomorrow.AddDays(1), 0));
        var facilityId = Organization.FacilityId;
        object[] entries =
        [
            new
            {
                kind = "Availability", key = "A-1", version = 1, facilityId,
                availability = new { person = Number, startsAt, endsAt, state = "Away", diagnosis = "secret-detail" },
            },
            new
            {
                kind = "Availability", key = "A-1", version = 1, facilityId, salary = "secret-detail",
                availability = new { person = Number, startsAt, endsAt, state = "Away" },
            },
            new
            {
                kind = "Availability", key = "A-1", version = 1, facilityId,
                availability = new { person = Number, startsAt, endsAt, state = "Sick" },
            },
            new
            {
                kind = "Certificate", key = "C-1", version = 1, facilityId,
                certificate = new { person = Number, skill = "High voltage", validFrom = Today, result = "secret-detail" },
            },
        ];

        foreach (var entry in entries)
        {
            var answer = await SendAsync(key, entry);
            Assert.Equal(Unreadable, answer.Refusal);
            Assert.DoesNotContain("secret-detail", answer.Body.GetRawText(), StringComparison.Ordinal);
        }

        Assert.Equal(0, await CountAsync("org.inbox_events"));
        Assert.Equal(0, await CountAsync("org.outside_availabilities"));
        Assert.Equal(0, await CountAsync("platform.audit_events", "details::text LIKE '%secret-detail%'"));
    }

    [Fact]
    public async Task ThePlannerSeesOnlyWhatPlanningNeeds()
    {
        await AddDayShiftAsync(Member);
        await ApplyAsync(await ConnectWithPersonAsync(), DayOf(Tomorrow));

        var row = Assert.Single(await ConflictsAsync());

        Assert.Equal(
            [
                "id", "membershipId", "name", "conflict", "review", "state", "startsAt", "endsAt", "skillName", "validFrom",
                "validUntil", "isWithdrawn", "receivedAt", "decidedAt", "version",
            ],
            row.EnumerateObject().Select(field => field.Name));
        Assert.Equal((Member, "Shift", "Open", "Away"), (
            row.GetProperty("membershipId").GetGuid(), TextOf(row, "conflict"), TextOf(row, "review"), TextOf(row, "state")));
        Assert.DoesNotContain(Number, row.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(Source, row.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnotherScopeOrSiteBringsNothing()
    {
        var elsewhere = await Admin.AddFacilityAsync("SOUTH");
        var key = await ConnectWithPersonAsync();
        var parts = await ConnectAsync("parts", "SendParts");

        Assert.Equal(MissingScope, (await SendAsync(parts, DayOf(Tomorrow))).Refusal);
        Assert.Equal(MissingScope, (await SendAsync(
            key, PeriodOf(At(Tomorrow, 0), At(Tomorrow, Eight), site: elsewhere))).Refusal);
        // A connection for parts cannot hide a person beside its own content.
        var hidden = await SendAsync(parts, new
        {
            kind = "Stock",
            key = "S-1",
            version = 1,
            facilityId = Organization.FacilityId,
            stock = new
            {
                warehouseCode = "MAIN",
                at = Api.Clock.GetUtcNow(),
                items = new[] { new { code = "P-1", quantity = 1 } },
            },
            availability = new { person = Number, startsAt = At(Tomorrow, 0), endsAt = At(Tomorrow, Eight), state = "Away" },
        });
        Assert.Equal(HttpStatusCode.BadRequest, hidden.Status);
        Assert.Equal(["kind"], hidden.Fields);
        Assert.Equal(0, await CountAsync("org.inbox_events"));
    }

    [Fact]
    public async Task SomebodyOfAnotherSiteIsNotFound()
    {
        var elsewhere = await Admin.AddFacilityAsync("SOUTH");
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", elsewhere, Member);
        var key = await ConnectWithPersonAsync();

        var answer = await SendAsync(key, DayOf(Tomorrow));

        Assert.Equal("Failed", TextOf(answer.Body, "state"));
        Assert.Equal(["availability.person: not_supported"], FieldsOf(answer));
        Assert.Equal(0, await CountAsync("org.outside_availabilities"));
    }

    [Fact]
    public async Task AnUnknownPersonWaitsUntilSomebodyMatchesTheNumber()
    {
        await AddDayShiftAsync(Member);
        var key = await ConnectAsync();
        var sent = await SendAsync(key, DayOf(Tomorrow));
        Assert.Equal(("Failed", "availability.person: not_supported"), (
            TextOf(sent.Body, "state"), Assert.Single(FieldsOf(sent))));

        await MatchAsync();
        var waiting = Assert.Single(ItemsOf(await Admin.ReadAsync("integrations/events?state=Failed")));
        var replayed = await Admin.PostAsync(
            $"integrations/events/{sent.Id}/replay", new { version = waiting.GetProperty("version").GetInt32() });

        Assert.Equal("Applied", TextOf(replayed.Body, "state"));
        Assert.Single(await ConflictsAsync());
    }

    [Fact]
    public async Task ARecordDoesNotMoveToAnotherPersonAndASkillHasToBeOurs()
    {
        var other = await SignInAsync("second", Role.Technician);
        var key = await ConnectWithPersonAsync();
        await MatchAsync(other.Member, "P-200");
        await ApplyAsync(key, DayOf(Tomorrow));

        var moved = await SendAsync(key, PeriodOf(At(Tomorrow, 0), At(Tomorrow, Eight), version: 2, person: "P-200"));
        var unknown = await SendAsync(key, ProofOf(Today, null, skill: "Diving"));

        Assert.Equal(["availability.person: not_supported"], FieldsOf(moved));
        Assert.Equal(["certificate.skill: not_supported"], FieldsOf(unknown));
        Assert.Equal(1, await CountAsync("org.outside_availabilities", $"membership_id = '{Member}'"));
    }

    [Fact]
    public async Task ANumberMeansOnePersonOnly()
    {
        var other = await SignInAsync("second", Role.Technician);
        Assert.Equal(["sourceSystem"], (await TryMatchAsync()).Fields);
        await ConnectAsync("parts", "SendParts");
        Assert.Equal(["sourceSystem"], (await TryMatchAsync(source: "parts")).Fields);
        await ConnectAsync();
        Assert.Equal(["membershipId"], (await TryMatchAsync(Guid.NewGuid())).Fields);
        await MatchAsync();

        Assert.Equal(Matched, (await TryMatchAsync(other.Member)).Refusal);
        Assert.Equal(Matched, (await TryMatchAsync(Member, "P-101")).Refusal);
        Assert.Equal(Forbidden, (await Technician.GetAsync(People)).Refusal);
        Assert.Equal(1, await CountAsync("org.outside_people"));
    }

    [Fact]
    public async Task WithoutTheMatchNothingOfThePersonIsLeft()
    {
        await AddDayShiftAsync(Member);
        await AddQualifiedSkillAsync();
        var key = await ConnectAsync();
        var match = await MatchAsync();
        await ApplyAsync(key, DayOf(Tomorrow));
        await ApplyAsync(key, ProofOf(Today, null));

        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{People}/{match.Id}")).Status);

        Assert.Empty(ItemsOf(await Admin.ReadAsync(People)));
        Assert.Equal(0, await CountAsync("org.outside_availabilities"));
        Assert.Equal(0, await CountAsync("org.outside_certificates"));
        Assert.Equal(0, await CountAsync("org.inbox_events"));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.DeleteAsync($"{People}/{match.Id}")).Status);
    }

    [Fact]
    public async Task AfterANewMatchTheSameVersionsBringThePersonBack()
    {
        await AddQualifiedSkillAsync();
        var key = await ConnectAsync();
        var match = await MatchAsync();
        // The spaces around a number do not make another person.
        var period = PeriodOf(At(Tomorrow, 0), At(Tomorrow.AddDays(1), 0), person: $" {Number} ");
        var proof = ProofOf(Today, null);
        await ApplyAsync(key, period);
        await ApplyAsync(key, proof);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{People}/{match.Id}")).Status);
        await MatchAsync();

        Assert.False((await ApplyAsync(key, period)).GetProperty("isRepeated").GetBoolean());
        Assert.False((await ApplyAsync(key, proof)).GetProperty("isRepeated").GetBoolean());

        Assert.Equal(1, await CountAsync("org.outside_availabilities", $"membership_id = '{Member}'"));
        Assert.Equal(1, await CountAsync("org.outside_certificates", $"membership_id = '{Member}'"));
        Assert.True((await ApplyAsync(key, period)).GetProperty("isRepeated").GetBoolean());
    }

    [Fact]
    public async Task WithoutTheMatchTheEntriesOfOthersStay()
    {
        const string Longer = Number + "1";
        await AddQualifiedSkillAsync();
        var other = await SignInAsync("second", Role.Technician);
        var (key, second) = (await ConnectAsync(), await ConnectAsync("agency"));
        var match = await MatchAsync();
        await MatchAsync(other.Member, Longer);
        await ApplyAsync(key, DayOf(Tomorrow));
        // An entry that did not fit goes too.
        await SendAsync(key, ProofOf(Today, null, "C-9", skill: "Diving"));
        await ApplyAsync(key, PeriodOf(At(Tomorrow, 0), At(Tomorrow, Eight), record: "A-2", person: Longer));
        await ApplyAsync(key, ProofOf(Today, null, "C-2", person: Longer));
        // The same number means somebody else in another system.
        await SendAsync(second, DayOf(Tomorrow));
        await Organization.ExecuteAsync(
            "INSERT INTO org.inbox_events (tenant_id, id, connector_id, source_system, kind, external_key, external_version, "
            + "facility_id, payload, content_hash, state, attempts, error_fields, received_at, version) "
            + "SELECT tenant_id, gen_random_uuid(), connector_id, source_system, 'Order', 'O-1', 1, facility_id, payload, "
            + "content_hash, 'Failed', 1, error_fields, now(), 1 FROM org.inbox_events "
            + "WHERE tenant_id = $1 AND source_system = 'staff' AND external_key = 'A-1'",
            Organization.Id);
        Assert.Equal(6, await CountAsync("org.inbox_events"));

        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{People}/{match.Id}")).Status);

        Assert.Equal(4, await CountAsync("org.inbox_events"));
        Assert.Equal(2, await CountAsync("org.inbox_events", "source_system = 'staff' AND external_key IN ('A-2', 'C-2')"));
        Assert.Equal(1, await CountAsync("org.inbox_events", "source_system = 'agency' AND kind = 'Availability'"));
        Assert.Equal(1, await CountAsync("org.inbox_events", "kind = 'Order'"));
        Assert.Equal(2, await CountAsync("org.outside_availabilities")
            + await CountAsync("org.outside_certificates"));
    }

    [Fact]
    public async Task AnotherOrganizationSeesAndDecidesNothing()
    {
        await AddDayShiftAsync(Member);
        await ApplyAsync(await ConnectWithPersonAsync(), DayOf(Tomorrow));
        var conflict = Assert.Single(await ConflictsAsync());
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        Assert.Empty(await ConflictsAsync(planner: stranger));
        Assert.Empty(ItemsOf(await stranger.ReadAsync(People)));
        Assert.Equal(HttpStatusCode.NotFound, (await DecideAsync(stranger, conflict, isAccepted: true)).Status);
        // The same number and record mean somebody else there.
        var issued = await stranger.PostAsync("integrations/connectors", new
        {
            name = "Staff",
            sourceSystem = Source,
            scopes = PeopleScope,
            facilityIds = new[] { other.FacilityId },
            validDays = 30,
        });
        var answer = await SendAsync(
            TextOf(issued.Body, "key")!, PeriodOf(At(Tomorrow, 0), At(Tomorrow, Eight), site: other.FacilityId));
        Assert.Equal(["availability.person: not_supported"], FieldsOf(answer));
        Assert.Equal("Open", TextOf(Assert.Single(await ConflictsAsync()), "review"));
    }

    [Fact]
    public async Task OnlyAPlannerOfASiteOfThePersonDecidesAndOnlyOnTheNewestVersion()
    {
        var elsewhere = await Admin.AddFacilityAsync("SOUTH");
        var far = await SignInAsync("far", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", elsewhere, far.Member);
        await AddDayShiftAsync(Member);
        // Somebody with a role in the whole organization works in every site.
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", Organization.FacilityId, Member);
        var key = await ConnectWithPersonAsync();
        await ApplyAsync(key, DayOf(Tomorrow));
        var conflict = Assert.Single(await ConflictsAsync($"?facilityId={Organization.FacilityId}"));

        Assert.Empty(await ConflictsAsync(planner: far.Client));
        Assert.Equal(HttpStatusCode.NotFound, (await DecideAsync(far.Client, conflict, isAccepted: false)).Status);
        Assert.Equal(Forbidden, (await Technician.GetAsync(Conflicts)).Refusal);
        await ApplyAsync(key, PeriodOf(At(Tomorrow, 0), At(Tomorrow, Eight + Length), version: 2));
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"), (await DecideAsync(Planner, conflict, isAccepted: false)).Refusal);

        await DecidedAsync(isAccepted: false);

        Assert.Single(await ConflictsAsync("?review=Ignored"));
        // A second thought is possible.
        var other = Assert.Single(await ConflictsAsync("?review=Ignored"));
        Assert.Equal("Accepted", TextOf((await DecideAsync(Planner, other, isAccepted: true)).Body, "review"));
    }

    private static string[] FieldsOf(Answer answer) =>
        [.. answer.Body.GetProperty("errorFields").EnumerateArray().Select(field => field.GetString()!)];
}
