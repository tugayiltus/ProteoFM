using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class MeterAccessTests(DatabaseFixture database) : MeterTestBase(database)
{
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string) WrongTarget = (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    [Fact]
    public async Task ATechnicianReadsMetersButDoesNotChangeTheirRulesOrHistory()
    {
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 12);
        var line = (await HistoryAsync(meter))[0].GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await Technician.GetAsync($"meters/{meter}")).Status);
        Assert.Equal(
            Forbidden,
            (await Technician.PostAsync("meters", new { assetId = Pump, unit = Hours, kind = "Counter", terms = ReadingTerms() }))
            .Refusal);
        Assert.Equal(
            Forbidden,
            (await Technician.PutAsync($"meters/{meter}", new { version = 2, isActive = false, terms = ReadingTerms() })).Refusal);
        Assert.Equal(
            Forbidden,
            (await Technician.PostAsync($"meters/{meter}/rules", new { condition = "Above", terms = Rule(1) })).Refusal);
        Assert.Equal(
            Forbidden,
            (await Technician.PostAsync(
                $"meters/{meter}/readings/{line}/correct", new { value = 1, reason = "Wrong." })).Refusal);
        Assert.Equal(
            Forbidden,
            (await Technician.PostAsync($"meters/{meter}/reset", new { version = 2, value = 0, reason = "New." })).Refusal);
    }

    [Fact]
    public async Task APersonWhoOnlyAsksForWorkSeesNoMeter()
    {
        var meter = await AddMeterAsync();
        var requester = (await SignInAsync("asks", Role.Requester)).Client;

        Assert.Equal(Forbidden, (await requester.GetAsync("meters")).Refusal);
        Assert.Equal(Forbidden, (await requester.GetAsync($"meters/{meter}/history")).Refusal);
        Assert.Equal(Forbidden, (await ReadingAsync(meter, 1, person: requester)).Refusal);
    }

    [Fact]
    public async Task AMeterOfAnotherSiteDoesNotExistForATechnician()
    {
        var asset = await AddAssetAsync("P-2", await Admin.AddFacilityAsync("NORTH"));
        var team = await Admin.PostAsync("teams", new
        {
            facilityId = (await Admin.ReadAsync($"assets/{asset}")).GetProperty("facilityId").GetGuid(),
            name = "North",
        });
        var created = await Planner.PostAsync(
            "meters", new { assetId = asset, unit = Hours, kind = "Counter", terms = ReadingTerms() with { ReadingTeamId = team.Id } });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var meter = MeterOf(created.Body).GetProperty("id").GetGuid();

        Assert.Equal(NotFound, (await Technician.GetAsync($"meters/{meter}")).Refusal);
        Assert.Equal(NotFound, (await Technician.GetAsync($"meters/{meter}/history")).Refusal);
        Assert.Equal(NotFound, (await ReadingAsync(meter, 1)).Refusal);
        Assert.Empty(ItemsOf(await Technician.ReadAsync("meters")));
        Assert.Single(ItemsOf(await Planner.ReadAsync("meters")));
    }

    [Fact]
    public async Task TheListFindsMetersByTextAssetAndState()
    {
        var late = await AddMeterAsync(nextAt: Now.AddDays(-1));
        var other = await AddMeterAsync(asset: await AddAssetAsync("P-9"));
        await RecordAsync(other, 3);

        Assert.Equal([late, other], await IdsAsync("meters"));
        Assert.Equal([other], await IdsAsync("meters?search=p-9"));
        Assert.Equal([late], await IdsAsync($"meters?assetId={Pump}"));
        Assert.Equal([late], await IdsAsync("meters?overdue=true"));
        Assert.Equal([other], await IdsAsync("meters?overdue=false"));
        var row = ItemsOf(await Planner.ReadAsync("meters?overdue=false"))[0];
        Assert.Equal(3, row.GetProperty("present").GetProperty("value").GetDecimal());

        async Task<IEnumerable<Guid>> IdsAsync(string path) =>
            ItemsOf(await Planner.ReadAsync(path)).Select(one => one.GetProperty("id").GetGuid()).ToList();
    }

    [Fact]
    public async Task ARuleNamesNoSensitiveCategory()
    {
        var closed = await AddCategoryAsync("Staff matters");
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(closed, Team)).Status);
        var meter = await AddMeterAsync();

        Assert.Equal(
            WrongTarget,
            (await Planner.PostAsync(
                $"meters/{meter}/rules", new { condition = "Above", terms = Rule(1) with { CategoryId = closed } })).Refusal);

        await AddRuleAsync(meter, "Above", Rule(1));
        Assert.Equal((HttpStatusCode.Conflict, "meter.category_in_use"), (await MakeSensitiveAsync(Category, Team)).Refusal);
    }

    [Fact]
    public async Task WrongTermsAreRefusedByField()
    {
        var terms = ReadingTerms() with { IntervalDays = 0, ReadingTitle = " ", NextReadingAt = Now.AddYears(11) };

        var refused = await Planner.PostAsync(
            "meters", new { assetId = Pump, unit = new string('x', 21), kind = "Counter", terms });

        Assert.Equal("meter.interval_range", CodeOf(refused, "intervalDays"));
        Assert.Equal("meter.next_reading_range", CodeOf(refused, "nextReadingAt"));
        Assert.Equal("required", CodeOf(refused, "readingTitle"));
        Assert.Equal("too_long", CodeOf(refused, "unit"));
    }

    [Fact]
    public async Task WorkOfASensitiveCategoryIsNoWorkOfTheMeterForOthers()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "Above", Rule(1));
        await RecordAsync(meter, 2);
        var work = Assert.Single(await RuleWorkAsync(rule));
        await RecordAsync(meter, 3, work: work);
        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", Category);

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "meter.wrong_work"), (await ReadingAsync(meter, 4, work: work)).Refusal);
        await AssertHiddenAsync(Technician, meter);
    }

    [Fact]
    public async Task WorkOutsideTheLimitOfAPersonIsNoWorkOfTheMeterForThem()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "Above", Rule(1));
        await RecordAsync(meter, 2);
        var work = Assert.Single(await RuleWorkAsync(rule));
        await RecordAsync(meter, 3, work: work);

        await LimitToAsync(Member, "calibration");

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "meter.wrong_work"), (await ReadingAsync(meter, 4, work: work)).Refusal);
        await AssertHiddenAsync(Technician, meter);
    }

    [Fact]
    public async Task WorkInTheOldSiteOfAnAssetIsHiddenFromThePeopleOfTheNewOne()
    {
        var site = await Admin.AddFacilityAsync("NORTH");
        var asset = await AddAssetAsync("P-2", site);
        var team = (await Admin.PostAsync("teams", new { facilityId = site, name = "North" })).Id;
        var created = await Planner.PostAsync("meters", new
        {
            assetId = asset,
            unit = Hours,
            kind = "Counter",
            terms = ReadingTerms() with { ReadingTeamId = team },
        });
        var meter = MeterOf(created.Body).GetProperty("id").GetGuid();
        var rule = await AddRuleAsync(meter, "Above", Rule(1) with { TeamId = team });
        Assert.Equal(HttpStatusCode.OK, (await ReadingAsync(meter, 2, person: Planner)).Status);
        var work = Assert.Single(await RuleWorkAsync(rule));
        Assert.Equal(HttpStatusCode.OK, (await ReadingAsync(meter, 3, work: work, person: Planner)).Status);

        await MoveAssetAsync(asset, Organization.FacilityId);

        await AssertHiddenAsync(Technician, meter);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "meter.wrong_work"), (await ReadingAsync(meter, 4, work: work)).Refusal);
        Assert.Equal(work, (await ReadRuleAsync(meter, rule)).GetProperty("openWork").GetProperty("id").GetGuid());
    }

    private static async Task AssertHiddenAsync(OrganizationClient person, Guid meter)
    {
        var rule = Assert.Single((await person.ReadAsync($"meters/{meter}")).GetProperty("rules").EnumerateArray());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, rule.GetProperty("openWork").ValueKind);
        Assert.All(
            ItemsOf(await person.ReadAsync($"meters/{meter}/history")),
            line => Assert.Equal(System.Text.Json.JsonValueKind.Null, line.GetProperty("work").ValueKind));
    }
}
