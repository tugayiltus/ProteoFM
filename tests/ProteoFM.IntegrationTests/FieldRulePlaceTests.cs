using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>The border is 300 meters around the center of the facility.</summary>
[Collection(nameof(RunsAlone))]
public sealed class FieldRulePlaceTests(DatabaseFixture database) : FieldRuleTestBase(database)
{
    private const double Latitude = 48.0;
    private const double Longitude = 11.0;
    private const double MetersOfADegree = 111_195.08;
    private const int KeepDays = 7;

    private string Center => $"locations/{Organization.FacilityId}/center";

    [Theory]
    [InlineData(100, 10, "Inside", null)]
    [InlineData(450, 10, "Outside", "place_outside")]
    [InlineData(295, 20, "Uncertain", "place_uncertain")]
    public async Task TheServerDecidesAboutTheBorder(double meters, double accuracy, string outcome, string? refusal)
    {
        var work = await PlacedWorkAsync();
        Assert.Equal(Unmet("place_required"), (await StartAsync(work)).Refusal);

        var place = PlaceOf(await MeasureAsync(work, meters, accuracy));

        Assert.Equal(outcome, TextOf(place, "outcome"));
        Assert.Equal(meters, place.GetProperty("distanceMeters").GetDouble(), tolerance: 1);
        Assert.Equal(accuracy, place.GetProperty("accuracyMeters").GetDouble());
        var started = await StartAsync(work);
        if (refusal is null)
        {
            Assert.Equal(HttpStatusCode.OK, started.Status);
        }
        else
        {
            Assert.Equal(Unmet(refusal), started.Refusal);
        }
    }

    [Fact]
    public async Task OnlyTheLastMeasurementCountsAndOnlyForFifteenMinutes()
    {
        var work = await PlacedWorkAsync();
        await MeasureAsync(work, 100);
        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        await MeasureAsync(work, 450);
        Assert.Equal(Unmet("place_outside"), (await StartAsync(work)).Refusal);

        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        await MeasureAsync(work, 100);
        Api.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        Assert.Equal(Unmet("place_required"), (await StartAsync(work)).Refusal);

        await MeasureAsync(work, 100);
        Api.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    [Fact]
    public async Task APlannerDecidesAboutAnUncertainPlace()
    {
        var work = await PlacedWorkAsync();
        var check = PlaceOf(await MeasureAsync(work, 295, 20)).GetProperty("id").GetGuid();

        Assert.Equal(Forbidden, (await ReviewAsync(Technician.Client, work, check, accept: true)).Refusal);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"),
            (await ReviewAsync(Admin, work, check, accept: true, reason: " ")).Refusal);
        Assert.Equal(NotFound, (await ReviewAsync(Admin, work, Guid.NewGuid(), accept: true)).Refusal);
        Assert.Equal(Unmet("place_uncertain"), (await StartAsync(work)).Refusal);

        Assert.Equal(HttpStatusCode.OK, (await ReviewAsync(Admin, work, check, accept: true)).Status);
        Assert.Equal(Outdated, (await ReviewAsync(Admin, work, check, accept: false)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    [Fact]
    public async Task ARefusedReviewLeavesOnlyAnotherMeasurement()
    {
        var work = await PlacedWorkAsync();
        var check = PlaceOf(await MeasureAsync(work, 295, 20)).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await ReviewAsync(Admin, work, check, accept: false)).Status);

        Assert.Equal(Unmet("place_uncertain"), (await StartAsync(work)).Refusal);
        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        await MeasureAsync(work, 100);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    /// <summary>The place and its exceptions belong to the work, so they are hidden with it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APlannerWhoMayNotSeeTheWorkDecidesNothingAboutItsPlace(bool isSensitive)
    {
        var (outsider, insider) = (await SignInAsync("outsider", Role.Planner), await SignInAsync("insider", Role.Planner));
        var work = await PlacedWorkAsync();
        var check = PlaceOf(await MeasureAsync(work, 295, 20)).GetProperty("id").GetGuid();
        if (isSensitive)
        {
            var category = await Admin.PostAsync("request-categories", new { name = "Private", priority = "High" });
            var team = await CreateTeamAsync(Technician.Member, insider.Member);
            Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category.Id, team)).Status);
            await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, category.Id);
        }
        else
        {
            await LimitToAsync(outsider.Member, "calibration");
        }

        var release = $"{ConditionsOf(work)}/{First}/release";
        var body = new { version = await WorkVersionAsync(work), reason = "The tablet is broken." };
        Assert.Equal(NotFound, (await outsider.Client.GetAsync(ConditionsOf(work))).Refusal);
        Assert.Equal(NotFound, (await ReviewAsync(outsider.Client, work, check, accept: true)).Refusal);
        Assert.Equal(NotFound, (await outsider.Client.PostAsync(release, body)).Refusal);
        Assert.Equal(NotFound, (await SendAsync(work, First, 100, 10, person: outsider.Client)).Refusal);
        Assert.Equal(Unmet("place_uncertain"), (await StartAsync(work)).Refusal);

        Assert.Equal(HttpStatusCode.OK, (await ReviewAsync(insider.Client, work, check, accept: true)).Status);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    [Fact]
    public async Task NobodyReviewsTheOwnPlaceAndNobodyReviewsAnOutsideOne()
    {
        await SetCenterAsync();
        await RuleAsync(PlaceAt("Start"));
        var planner = await SignInAsync("planner", Role.Planner);
        await Organization.GrantAsync(planner.Member, Organization.FacilityId, Role.Technician);
        var own = await SaveWorkAsync(("assignment", new { assigneeId = planner.Member }));
        var mine = PlaceOf(await MeasureAsync(own, 295, 20, planner.Client)).GetProperty("id").GetGuid();
        var other = await GivenWorkAsync();
        var outside = PlaceOf(await MeasureAsync(other, 450)).GetProperty("id").GetGuid();

        Assert.Equal(
            (HttpStatusCode.Conflict, "field_rule.own_exception"),
            (await ReviewAsync(planner.Client, own, mine, accept: true)).Refusal);
        Assert.Equal(NotFound, (await ReviewAsync(Admin, other, outside, accept: true)).Refusal);
    }

    [Fact]
    public async Task NobodyAsksForAPositionWithoutARule()
    {
        await SetCenterAsync();
        await RuleAsync(Reading(Second, "Start"), PlaceAt("HandIn"));
        var free = await GivenWorkAsync();

        // A condition of another kind, and one of a stage that is not present.
        Assert.Equal(NotFound, (await SendAsync(free, Second, 100, 10)).Refusal);
        Assert.Equal(WrongStatus, (await SendAsync(free, First, 100, 10)).Refusal);
        var created = await Admin.PostAsync("work-orders", Work(("proof", new { position = At(100, 10) })));

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal(0L, await CountAsync("place_checks", "true"));
    }

    [Fact]
    public async Task ThePositionIsStoredNowhere()
    {
        var work = await PlacedWorkAsync();
        await MeasureAsync(work, 100);

        var row = (string)(await Organization.ExecuteAsync(
            "SELECT row_to_json(c)::text FROM org.place_checks c WHERE tenant_id = $1", Organization.Id))!;
        var events = (string)(await Organization.ExecuteAsync(
            "SELECT json_agg(e)::text FROM platform.audit_events e WHERE tenant_id = $1", Organization.Id))!;

        foreach (var trace in new[] { "atitude", "ongitude" })
        {
            Assert.DoesNotContain(trace, row, StringComparison.Ordinal);
            Assert.DoesNotContain(trace, events, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task NewWorkIsCreatedOnlyInsideAndLeavesNoTraceOutside()
    {
        await SetCenterAsync();
        await RuleAsync(PlaceAt("Create"));

        foreach (var (meters, accuracy, code) in new[] { (450, 10, "place_outside"), (295, 20, "place_uncertain") })
        {
            Assert.Equal(Unmet(code), (await CreateAtAsync(meters, accuracy)).Refusal);
        }

        Assert.Equal(Unmet("place_required"), (await Admin.PostAsync("work-orders", Work())).Refusal);
        Assert.Equal(0L, await CountAsync("place_checks", "true"));
        Assert.Equal(HttpStatusCode.Created, (await CreateAtAsync(100, 10)).Status);
        Assert.Equal(1L, await CountAsync("place_checks", "outcome = 'Inside'"));
    }

    [Fact]
    public async Task ASecondTryWithANewMeasurementFindsTheSameWork()
    {
        await SetCenterAsync();
        await RuleAsync(PlaceAt("Create"));
        var key = Guid.NewGuid().ToString();

        var first = await CreateAtAsync(100, 10, key);
        var second = await CreateAtAsync(120, 15, key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), second.Refusal);
        Assert.Equal(1L, await CountAsync("work_orders", "true"));
    }

    [Fact]
    public async Task WhoeverOnlyLooksAtTheWorkDoesNotLearnWhereThePersonWas()
    {
        var work = await PlacedWorkAsync();
        await MeasureAsync(work, 450);
        Assert.Equal("Outside", TextOf(PlaceOf(await Admin.GetAsync(ConditionsOf(work))), "outcome"));
        var viewer = await SignInAsync("colleague", Role.Technician);
        await AssignAsync(work, assignee: null, await CreateTeamAsync(viewer.Member));

        var seen = Assert.Single((await viewer.Client.ReadAsync(ConditionsOf(work))).EnumerateArray());

        Assert.Equal(JsonValueKind.Null, seen.GetProperty("place").ValueKind);
        Assert.Equal("field_rule.place_required", TextOf(seen, "refusal"));
    }

    [Fact]
    public async Task AnOldOrImpossibleMeasurementIsRefused()
    {
        var work = await PlacedWorkAsync();
        var now = Api.Clock.GetUtcNow();

        foreach (var time in new[] { now.AddMinutes(-6), now.AddMinutes(2) })
        {
            Assert.Equal(Unmet("position_time"), (await SendAsync(work, First, 100, 10, time)).Refusal);
        }

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await SendAsync(work, First, 100, 0)).Refusal);
        Assert.Equal(0L, await CountAsync("place_checks", "true"));
    }

    [Fact]
    public async Task ADeviceThatKnowsNothingAboutThePlaceIsUncertain()
    {
        var work = await PlacedWorkAsync();

        var place = PlaceOf(await MeasureAsync(work, 100, 250_000));

        Assert.Equal("Uncertain", TextOf(place, "outcome"));
        Assert.Equal(250_000, place.GetProperty("accuracyMeters").GetDouble());
        Assert.Equal(Unmet("place_uncertain"), (await StartAsync(work)).Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await SendAsync(work, First, 100, -1)).Refusal);
    }

    [Fact]
    public async Task ACheckCountsOnlyForTheAssetItWasMeasuredAt()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var (near, moved) = (await AssetAsync("P-1", category.Id), await AssetAsync("P-2", category.Id));
        await RuleAsync(
            new { id = First, stage = "Start", kind = "Place", target = "Asset", radiusMeters = 300, keepDays = KeepDays });
        var work = await SaveWorkAsync(("assetId", near), ("assignment", new { assigneeId = Technician.Member }));
        await MeasureAsync(work, 100);

        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, WorkType, moved)).Status);

        Assert.Equal(Unmet("place_required"), (await StartAsync(work)).Refusal);
        Assert.Equal(JsonValueKind.Null, PlaceOf(await Technician.Client.GetAsync(ConditionsOf(work))).ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, WorkType, near)).Status);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    [Fact]
    public async Task WithoutACenterNothingIsAccepted()
    {
        await RuleAsync(PlaceAt("Start"));
        var work = await GivenWorkAsync();

        Assert.Equal(Unmet("place_no_center"), (await SendAsync(work, First, 100, 10)).Refusal);
        Assert.Equal(Unmet("place_required"), (await StartAsync(work)).Refusal);
    }

    [Fact]
    public async Task ManagersKeepTheCenter()
    {
        var empty = await Admin.ReadAsync(Center);
        Assert.Equal(0, empty.GetProperty("version").GetInt32());
        Assert.Equal(Forbidden, (await Technician.Client.PutAsync(Center, CenterOf(0))).Refusal);

        await SetCenterAsync();

        Assert.Equal(Outdated, (await Admin.PutAsync(Center, CenterOf(0))).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync(Center, CenterOf(1))).Status);
        Assert.Equal(2, (await Admin.ReadAsync(Center)).GetProperty("version").GetInt32());
        Assert.Equal(NotFound, (await Admin.PutAsync($"locations/{Guid.NewGuid()}/center", CenterOf(0))).Refusal);
        Assert.Equal(NotFound, (await Admin.PutAsync($"assets/{Guid.NewGuid()}/center", CenterOf(0))).Refusal);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"),
            (await Admin.PutAsync(Center, new { version = 2, latitude = 91, longitude = 0 })).Refusal);
    }

    [Fact]
    public async Task TheMeasurementGoesAwayAfterItsDaysAndTheOutcomeStays()
    {
        var work = await PlacedWorkAsync();
        await MeasureAsync(work, 100);

        Api.Clock.Advance(TimeSpan.FromDays(KeepDays) - TimeSpan.FromSeconds(1));
        await SweepAsync();
        Assert.Equal(1L, await CountAsync("place_checks", "distance_meters IS NOT NULL"));

        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        await SweepAsync();

        Assert.Equal(1L, await CountAsync(
            "place_checks",
            "measured_at IS NULL AND accuracy_meters IS NULL AND distance_meters IS NULL AND outcome = 'Inside'"));
    }

    private static object CenterOf(int version) => new { version, latitude = Latitude, longitude = Longitude };

    private static object PlaceAt(string stage) =>
        new { id = First, stage, kind = "Place", target = "Facility", radiusMeters = 300, keepDays = KeepDays };

    private static JsonElement PlaceOf(Answer conditions) => conditions.Body.EnumerateArray()
        .Single(item => item.GetProperty("id").GetGuid() == First).GetProperty("place");

    private async Task SetCenterAsync() =>
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync(Center, CenterOf(0))).Status);

    private async Task<Guid> AssetAsync(string code, Guid categoryId)
    {
        var asset = await Admin.PostAsync("assets", new
        {
            code,
            name = "Pump",
            categoryId,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync($"assets/{asset.Id}/center", CenterOf(0))).Status);
        return asset.Id;
    }

    private async Task<Guid> PlacedWorkAsync()
    {
        await SetCenterAsync();
        await RuleAsync(PlaceAt("Start"));
        return await GivenWorkAsync();
    }

    /// <summary>A position in the north of the center.</summary>
    private object At(double meters, double accuracy, DateTimeOffset? time = null) => new
    {
        latitude = Latitude + (meters / MetersOfADegree),
        longitude = Longitude,
        accuracyMeters = accuracy,
        measuredAt = time ?? Api.Clock.GetUtcNow(),
    };

    private Task<Answer> CreateAtAsync(double meters, double accuracy, string? key = null) =>
        Admin.PostAsync("work-orders", Work(("proof", new { position = At(meters, accuracy) })), key);

    private Task<Answer> SendAsync(
        Guid work, Guid condition, double meters, double accuracy, DateTimeOffset? time = null,
        OrganizationClient? person = null) =>
        (person ?? Technician.Client).PostAsync(
            $"{ConditionsOf(work)}/{condition}/position", At(meters, accuracy, time));

    private async Task<Answer> MeasureAsync(
        Guid work, double meters, double accuracy = 10, OrganizationClient? person = null)
    {
        var sent = await SendAsync(work, First, meters, accuracy, person: person);
        Assert.True(sent.Status == HttpStatusCode.OK, $"position: {sent.Status} {sent.Body}");
        return sent;
    }

    private async Task<Answer> ReviewAsync(
        OrganizationClient person, Guid work, Guid check, bool accept, string reason = "Seen at the gate.") =>
        await person.PostAsync(
            $"{ConditionsOf(work)}/{First}/review",
            new { version = await WorkVersionAsync(work), checkId = check, accept, reason });

    private async Task<long> CountAsync(string table, string condition) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM org.{table} WHERE tenant_id = $1 AND {condition}", Organization.Id))!;

    private async Task SweepAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        await worker.GetRequiredService<DueSweep>().RunAsync(Token);
    }
}
