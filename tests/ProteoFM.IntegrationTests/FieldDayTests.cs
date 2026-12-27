using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class FieldDayTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private static readonly TimeSpan Age = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan TooOld = TimeSpan.FromMinutes(100);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddDayShiftAsync(Member);
    }

    /// <summary>E05-T: the list is complete without a position and without a map.</summary>
    [Fact]
    public async Task TheDayWorksWithoutAPositionAndAMap()
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone with { Point = Gate }));

        var day = await ReadDayAsync(Today);

        Assert.Equal("None", TextOf(day, "mapProvider"));
        var row = Assert.Single(Rows(day, "visits"));
        Assert.Equal((visit.Id, "Planned"), (IdOf(row), TextOf(row, "state")));
        Assert.Equal(Gate.Latitude, row.GetProperty("work").GetProperty("point").GetProperty("latitude").GetDouble());
        Assert.Equal("Behind the gate", TextOf(row.GetProperty("work"), "placeNote"));
        var person = PersonOf(day, Member);
        Assert.True(IsEmpty(person, "lastPosition"));
        Assert.False(person.GetProperty("isWorking").GetBoolean());
        Assert.NotEmpty(Rows(person, "shifts"));
        Assert.Empty(Rows(await ReadDayAsync(Tomorrow), "visits"));
    }

    /// <summary>E05-T: a position always comes with its time and its age, apart from the place of the visit.</summary>
    [Fact]
    public async Task AnOldPositionSaysHowOldItIs()
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone with { Point = Gate }));
        var on = Today;
        await ArriveAsync(visit, PositionNow());
        Api.Clock.Advance(Age);

        var day = await ReadDayAsync(on);

        var position = PersonOf(day, Member).GetProperty("lastPosition");
        Assert.InRange(position.GetProperty("ageMinutes").GetInt32(), 20, 21);
        Assert.Equal("Arrive", TextOf(position, "step"));
        Assert.Equal(52.5, position.GetProperty("point").GetProperty("latitude").GetDouble());
        Assert.True(position.GetProperty("measuredAt").GetDateTimeOffset() < day.GetProperty("readAt").GetDateTimeOffset());
        var place = Assert.Single(Rows(day, "visits")).GetProperty("work").GetProperty("point");
        Assert.Equal(Gate.Latitude, place.GetProperty("latitude").GetDouble());
        Assert.True(IsEmpty(PersonOf(await ReadDayAsync(on.AddDays(1)), Member), "lastPosition"));
    }

    [Fact]
    public async Task TheVisitsFollowTheFilterOfTheSchedule()
    {
        var other = await SignInAsync("other", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, other.Member);
        var team = await CreateTeamAsync(Member);
        var own = await PlanVisitAsync(await TakeCallAsync(Telephone));
        var second = await PlanVisitAsync(await TakeCallAsync(Telephone), other.Member);

        var all = await ReadDayAsync(Today);
        var some = await ReadDayAsync(Today, $"&teamId={team}");
        var none = await ReadDayAsync(Today, "&search=nobody-has-this-name");

        Assert.Equal(
            new[] { own.Id, second.Id }.Order(), Rows(all, "visits").Select(IdOf).Order());
        Assert.Equal([own.Id], Rows(some, "visits").Select(IdOf));
        Assert.Equal([Member], Rows(some, "people").Select(IdOf));
        Assert.Empty(Rows(none, "visits"));
        Assert.Empty(Rows(none, "people"));
    }

    [Fact]
    public async Task TheDayShowsWhatSomebodyWorksOn()
    {
        var work = await TakeCallAsync(Telephone with { Assignee = Member });
        await ActAsync(Technician, work, "start");

        var person = PersonOf(await ReadDayAsync(Today), Member);

        Assert.True(person.GetProperty("isWorking").GetBoolean());
        Assert.Equal(work, IdOf(person.GetProperty("workingOn")));
        Assert.False(IsEmpty(person, "workingSince"));
    }

    /// <summary>Whoever is still there is not lost when the booking was yesterday or the person has another role now.</summary>
    [Fact]
    public async Task TodayShowsEveryVisitThatHasNotEnded()
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone));
        await PlanVisitAsync(await TakeCallAsync(Telephone), startsAt: At(Today, Eight));
        var began = Today;
        await ArriveAsync(visit);
        var saved = await Planner.PutAsync($"members/{Member}/roles", new
        {
            version = 1,
            grants = new[] { new { role = "Requester", facilityId = Organization.FacilityId } },
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);

        Assert.Equal([visit.Id], Rows(await ReadDayAsync(began), "visits").Select(IdOf));
        await GoToAsync(At(began.AddDays(1), Eight));

        var row = Assert.Single(Rows(await ReadDayAsync(Today), "visits"));
        Assert.Equal((visit.Id, "Arrived"), (IdOf(row), TextOf(row, "state")));
        Assert.Empty(Rows(await ReadDayAsync(Tomorrow), "visits"));
        var closed = await TryCloseAsync(Planner, visit with { Body = row });
        Assert.Equal(HttpStatusCode.OK, closed.Status);
        Assert.Empty(Rows(await ReadDayAsync(Today), "visits"));
    }

    [Fact]
    public async Task OnlyADispatcherReadsTheDay()
    {
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await Technician.GetAsync($"field-day?facilityId={Organization.FacilityId}")).Status);
        Assert.Equal(["on"], (await Planner.GetAsync(
            $"field-day?facilityId={Organization.FacilityId}&on=1900-01-01")).Fields);
    }

    [Fact]
    public async Task TheDistanceSortsPeopleWhoAreFreeAtTheSameTime()
    {
        var near = await SignInAsync("near", Role.Technician);
        var silent = await SignInAsync("silent", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, near.Member, silent.Member);
        await VisitOnceAsync(Technician, Member, PositionNow(latitude: 53));
        await VisitOnceAsync(near.Client, near.Member, PositionNow(latitude: 52.52, longitude: 13.41));
        var call = await TakeCallAsync(Telephone with { Point = Gate });

        var found = await CandidatesAsync(call);

        Assert.Equal([near.Member, Member, silent.Member], found.Select(MemberOf));
        Assert.InRange(found[0].GetProperty("distanceKilometers").GetDouble(), 0.1, 1);
        Assert.InRange(found[1].GetProperty("distanceKilometers").GetDouble(), 45, 60);
        Assert.True(IsEmpty(found[2], "distanceKilometers"));
        // The planner sees where the distance comes from, and how old it is.
        Assert.Equal("Arrive", found[0].GetProperty("positionSource").GetString());
        Assert.Equal(TimeSpan.Zero, found[0].GetProperty("positionAt").GetDateTimeOffset().Offset);
        Assert.True(IsEmpty(found[2], "positionSource"));
        Assert.True(IsEmpty(found[2], "positionAt"));

        // Without a place of the fault, and with old positions, the free time alone decides.
        Assert.All(
            await CandidatesAsync(await TakeCallAsync(Telephone)),
            row => Assert.True(IsEmpty(row, "distanceKilometers")));
        await Organization.ExecuteAsync(
            "UPDATE org.visit_positions SET measured_at = measured_at - interval '3 hours' WHERE tenant_id = $1",
            Organization.Id);
        Assert.All(await CandidatesAsync(call), row => Assert.True(IsEmpty(row, "distanceKilometers")));
    }

    [Fact]
    public async Task WhoLacksTheSkillIsNotProposed()
    {
        var able = await SignInAsync("able", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, able.Member);
        await SetProfileAsync(able.Member, [await AddSkillAsync()], WorkType);
        var call = await TakeCallAsync(Telephone);

        Assert.Equal([able.Member], (await CandidatesAsync(call)).Select(MemberOf));
        Assert.Equal(["minutes"], (await Planner.GetAsync($"work-orders/{call}/visit-candidates?minutes=0")).Fields);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "schedule.estimate_missing"),
            (await Planner.GetAsync($"work-orders/{await AddWorkAsync(minutes: null)}/visit-candidates")).Refusal);
    }

    /// <summary>The distance orders only people who may do the work.</summary>
    [Fact]
    public async Task TheNearestPersonWithoutAValidQualificationIsNotProposed()
    {
        var far = await SignInAsync("far", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, far.Member);
        await VisitOnceAsync(Technician, Member, PositionNow(latitude: 52.52, longitude: 13.41));
        await VisitOnceAsync(far.Client, far.Member, PositionNow(latitude: 53));
        var skill = (await Planner.PostAsync(
            "skills", new { name = "High voltage", workTypeIds = new[] { WorkType }, needsQualification = true })).Id;
        await SetProfileAsync(Member, [skill]);
        await SetProfileAsync(far.Member, [skill]);
        await QualifyAsync(Member, Today.AddDays(-1));
        await QualifyAsync(far.Member, null);

        var found = await CandidatesAsync(await TakeCallAsync(Telephone with { Point = Gate }));

        Assert.Equal([far.Member], found.Select(MemberOf));

        async Task QualifyAsync(Guid member, DateOnly? validUntil) => Assert.Equal(HttpStatusCode.OK, (await Planner.PostAsync(
            $"workforce/{member}/qualifications",
            new { skillId = skill, validFrom = Today.AddYears(-1), validUntil })).Status);
    }

    private static IReadOnlyList<JsonElement> Rows(JsonElement row, string name) =>
        [.. row.GetProperty(name).EnumerateArray()];

    private static JsonElement PersonOf(JsonElement day, Guid member) =>
        Rows(day, "people").Single(row => IdOf(row) == member);

    private static Guid MemberOf(JsonElement row) => row.GetProperty("membershipId").GetGuid();

    private async Task<IReadOnlyList<JsonElement>> CandidatesAsync(Guid work) =>
        [.. (await Planner.ReadAsync($"work-orders/{work}/visit-candidates")).EnumerateArray()];

    /// <summary>One finished visit, so that a position is there and the time is free again.</summary>
    private async Task VisitOnceAsync(OrganizationClient person, Guid member, Position position)
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone), member);
        var arrived = await TryArriveAsync(person, visit, position);
        Assert.Equal(HttpStatusCode.OK, arrived.Status);
        Assert.Equal(HttpStatusCode.OK, (await TryFinishAsync(person, arrived)).Status);
    }
}
