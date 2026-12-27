using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A visit is no way around the field rules of the work.</summary>
public sealed class VisitFieldRuleTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private const double MetersOfADegree = 111_195.08;
    private const int Border = 300;
    private static readonly Guid AtTheSite = new("00000300-0000-0000-0000-000000000001");
    private static readonly Guid Picture = new("00000300-0000-0000-0000-000000000002");
    private static readonly Guid Pressure = new("00000300-0000-0000-0000-000000000003");

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddDayShiftAsync(Member);
        var center = await Planner.PutAsync(
            $"locations/{Organization.FacilityId}/center",
            new { version = 0, latitude = Gate.Latitude, longitude = Gate.Longitude });
        Assert.Equal(HttpStatusCode.OK, center.Status);
    }

    [Fact]
    public async Task TheArrivalWaitsForTheProofOfThePlace()
    {
        await RuleAsync(PlaceAtTheStart());
        var work = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(work);

        // The position of a visit is given freely and proves nothing.
        Assert.Equal(
            Unmet("place_required"),
            (await TryArriveAsync(Technician, visit, PositionNow(Gate.Latitude, Gate.Longitude))).Refusal);
        await MeasureAsync(work, Border * 2);
        Assert.Equal(Unmet("place_outside"), (await TryArriveAsync(Technician, visit)).Refusal);
        Assert.Equal(0, await CountAsync("org.visits", "arrived_at IS NOT NULL"));
        Assert.Equal(0, await CountAsync("org.visit_positions"));

        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        await MeasureAsync(work, 0);
        await ArriveAsync(visit);
    }

    /// <summary>What is made at the place is asked for by the start and the hand-in, also after a visit has ended.</summary>
    [Fact]
    public async Task AFinishedVisitMeetsNoConditionOfTheWork()
    {
        await RuleAsync(
            PlaceAtTheStart(),
            new { id = Picture, stage = "HandIn", kind = "LivePicture" },
            new { id = Pressure, stage = "HandIn", kind = "FinalMeasurement", quantity = "Pressure", unit = "Bar" });
        var work = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(work);
        await MeasureAsync(work, 0);
        await FinishAsync(await ArriveAsync(visit), note: "Pressure is 4 bar.");
        Assert.Equal("Assigned", TextOf(await ReadWorkAsync(work), "status"));

        Api.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(Unmet("place_required"), (await StepAsync(work, "start", version => new { version })).Refusal);
        await MeasureAsync(work, 0);
        await ActAsync(Technician, work, "start");

        var refused = await StepAsync(work, "submit", version => new { version, solution = "New seal." });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.Status);
        var missing = refused.Body.GetProperty("errors");
        Assert.True(missing.TryGetProperty(Picture.ToString(), out _));
        Assert.True(missing.TryGetProperty(Pressure.ToString(), out _));
    }

    [Fact]
    public async Task ConditionsOfTheHandInDoNotStopTheArrival()
    {
        await RuleAsync(new { id = Picture, stage = "HandIn", kind = "LivePicture" });

        await FinishAsync(await ArriveAsync(await PlanVisitAsync(await TakeCallAsync(Telephone))));
    }

    /// <summary>The start has proven the place of this round, so the next arrival does not ask again.</summary>
    [Fact]
    public async Task BegunWorkAsksForNoSecondProof()
    {
        await RuleAsync(PlaceAtTheStart());
        var work = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(work);
        await MeasureAsync(work, 0);
        await ActAsync(Technician, work, "start");
        Api.Clock.Advance(TimeSpan.FromMinutes(16));

        await ArriveAsync(visit);
    }

    /// <summary>A handover does not stop begun work, so its state says nothing about the new person.</summary>
    [Fact]
    public async Task TheStartOfSomebodyElseProvesNothing()
    {
        await RuleAsync(PlaceAtTheStart());
        var next = await SignInAsync("next", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, next.Member);
        var work = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(work);
        await MeasureAsync(work, 0);
        await ActAsync(Technician, work, "start");
        var handed = await Planner.PostAsync($"bookings/{visit.Body.GetProperty("bookingId").GetGuid()}/handover", new
        {
            version = visit.Body.GetProperty("bookingVersion").GetInt32(),
            membershipId = next.Member,
            startsAt = At(Today, Noon),
            reason = "End of the shift.",
        });
        Assert.True(handed.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"handover: {handed.Status} {handed.Body}");
        Assert.Equal("InProgress", TextOf(await ReadWorkAsync(work), "status"));

        var own = visit with { Body = await next.Client.ReadAsync($"visits/{visit.Id}") };
        Assert.Equal(Unmet("place_required"), (await TryArriveAsync(next.Client, own)).Refusal);
        await MeasureAsync(work, 0, next.Client);
        Api.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.OK, (await TryArriveAsync(next.Client, own)).Status);
    }

    /// <summary>A new round asks again, also when the timer of the same person has gone on in it.</summary>
    [Theory]
    [InlineData("return")]
    [InlineData("reopen")]
    public async Task AStartBeforeANewRoundProvesNothing(string step)
    {
        await RuleAsync(PlaceAtTheStart());
        var work = await TakeCallAsync(Telephone);
        await PlanVisitAsync(work);
        await MeasureAsync(work, 0);
        await ActAsync(Technician, work, "start");
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New seal." });
        if (step == "reopen")
        {
            await ActAsync(Planner, work, "close");
        }

        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ActAsync(Planner, work, step, version => new { version, reason = "It leaks again." });
        if (step == "return")
        {
            Api.Clock.Advance(TimeSpan.FromMinutes(1));
            await ActAsync(Technician, work, "hold", version => new { version, reason = "Other", note = "Lunch." });
            await ActAsync(Technician, work, "resume");
            // Nobody is asked where they are while no visit waits.
            Assert.Equal(WrongStatus, (await TryMeasureAsync(work, 0)).Refusal);
        }

        var visit = await PlanVisitAsync(work);
        Assert.Equal(Unmet("place_required"), (await TryArriveAsync(Technician, visit)).Refusal);
        await MeasureAsync(work, 0);
        await ArriveAsync(visit);
    }

    private static (HttpStatusCode, string) Unmet(string code) =>
        (HttpStatusCode.UnprocessableEntity, $"field_rule.{code}");

    private static object PlaceAtTheStart() =>
        new { id = AtTheSite, stage = "Start", kind = "Place", target = "Facility", radiusMeters = Border, keepDays = 7 };

    private async Task RuleAsync(params object[] conditions)
    {
        var rules = $"work-types/{WorkType}/field-rules";
        var saved = await Planner.PutAsync($"{rules}/draft", new { version = await VersionAsync(), conditions });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await Planner.PostAsync($"{rules}/publish", new { version = await VersionAsync() });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");

        async Task<int> VersionAsync() => (await Planner.ReadAsync(rules)).GetProperty("version").GetInt32();
    }

    /// <summary>Proves the place with a position in the north of the center.</summary>
    private async Task MeasureAsync(Guid work, double meters, OrganizationClient? person = null)
    {
        var sent = await TryMeasureAsync(work, meters, person);
        Assert.True(sent.Status == HttpStatusCode.OK, $"position: {sent.Status} {sent.Body}");
    }

    private Task<Answer> TryMeasureAsync(Guid work, double meters, OrganizationClient? person = null) =>
        (person ?? Technician).PostAsync($"work-orders/{work}/field-conditions/{AtTheSite}/position", new
        {
            latitude = Gate.Latitude + (meters / MetersOfADegree),
            longitude = Gate.Longitude,
            accuracyMeters = 10,
            measuredAt = Api.Clock.GetUtcNow(),
        });

    private async Task<Answer> StepAsync(Guid work, string step, Func<int, object> createBody) =>
        await Technician.PostAsync($"work-orders/{work}/{step}", createBody(await WorkVersionAsync(work)));
}
