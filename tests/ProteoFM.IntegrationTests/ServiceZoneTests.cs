using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Named areas, the people who serve them, and what they mean for a booking.</summary>
public sealed class ServiceZoneTests(DatabaseFixture database) : PlanningTestBase(database)
{
    [Fact]
    public async Task WorkGoesOnlyToThePeopleOfTheZoneOfItsPlace()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var east = await AddLocationAsync("EAST");
        var floor = await AddLocationAsync("EAST-1", east, "Floor");
        var west = await AddLocationAsync("WEST");
        var zone = await AddZoneAsync("East", east, Member);
        var inside = await AddPlacedWorkAsync(floor);
        var outside = await AddPlacedWorkAsync(west);

        // The zone reaches everything below its place. Who serves one area does not serve the rest of the site.
        Assert.Equal(
            Refused("schedule.no_zone"), (await TryBookAsync(inside, second.Member, At(Tomorrow, Eight))).Refusal);
        Assert.Equal(
            Refused("schedule.no_zone"), (await TryBookAsync(outside, Member, At(Tomorrow, Eight))).Refusal);
        await BookAsync(inside, Member, At(Tomorrow, Eight));
        await BookAsync(outside, second.Member, At(Tomorrow, Eight));

        // A zone out of use limits nobody.
        var saved = await Planner.PutAsync($"service-zones/{zone.Id}", new
        {
            version = zone.Version,
            name = "East",
            places = new[] { new { facilityId = Organization.FacilityId, locationId = east } },
            isActive = false,
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        await BookAsync(await AddPlacedWorkAsync(floor), second.Member, At(Tomorrow, Noon));
    }

    [Fact]
    public async Task AZoneOfAWholeSiteIncludesWorkWithoutALocation()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        await AddZoneAsync("Site", null, Member);
        var work = await AddPlacedWorkAsync();

        Assert.Equal(
            Refused("schedule.no_zone"), (await TryBookAsync(work, second.Member, At(Tomorrow, Eight))).Refusal);
        await BookAsync(work, Member, At(Tomorrow, Eight));
    }

    /// <summary>The right with its limit by work type comes first, then the zone, everywhere where people are chosen.</summary>
    [Fact]
    public async Task ALimitByWorkTypeAndAZoneHoldTogether()
    {
        var both = await SignInAsync("both", Role.Technician);
        var elsewhere = await SignInAsync("elsewhere", Role.Technician);
        var neither = await SignInAsync("neither", Role.Technician);
        await AddDayShiftAsync(Member, both.Member, elsewhere.Member, neither.Member);
        await AddZoneAsync("Site", null, Member, both.Member);
        await LimitToAsync(Member, "calibration");
        await LimitToAsync(both.Member, "corrective");
        await LimitToAsync(neither.Member, "calibration");
        var work = await AddPlacedWorkAsync();

        Assert.Equal(
            Refused("schedule.no_permission"), (await TryBookAsync(work, Member, At(Tomorrow, Eight))).Refusal);
        Assert.Equal(
            Refused("schedule.no_zone"), (await TryBookAsync(work, elsewhere.Member, At(Tomorrow, Eight))).Refusal);
        Assert.Equal(
            Refused("schedule.no_permission"), (await TryBookAsync(work, neither.Member, At(Tomorrow, Eight))).Refusal);
        var candidate = Assert.Single(
            (await Planner.ReadAsync($"work-orders/{work}/visit-candidates")).EnumerateArray());
        Assert.Equal(both.Member, candidate.GetProperty("membershipId").GetGuid());
        await BookAsync(work, both.Member, At(Tomorrow, Eight));
    }

    [Fact]
    public async Task TheZoneNamesItsPlacesAndPeople()
    {
        var other = await Admin.AddFacilityAsync("B2");
        var east = await AddLocationAsync("EAST");
        var created = await Planner.PostAsync("service-zones", new
        {
            name = " East and B2 ",
            places = new object[]
            {
                new { facilityId = Organization.FacilityId, locationId = east }, new { facilityId = other },
            },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        await Planner.PutAsync(
            $"service-zones/{created.Id}/members", new { version = created.Version, memberIds = new[] { Member } });

        var zone = Assert.Single(ItemsOf(await Planner.ReadAsync($"service-zones?facilityId={other}&isActive=true")));

        Assert.Equal("East and B2", TextOf(zone, "name"));
        Assert.Equal(2, zone.GetProperty("places").GetArrayLength());
        Assert.Equal(
            Member, Assert.Single(zone.GetProperty("members").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty(ItemsOf(await Planner.ReadAsync("service-zones?isActive=false")));
        Assert.Equal(2, await CountAsync(
            "platform.audit_events", $"subject_id = '{created.Id}' AND action LIKE 'service_zone.%'"));
    }

    [Fact]
    public async Task WrongPlacesPeopleAndNamesAreRefused()
    {
        var other = await Admin.AddFacilityAsync("B2");
        var east = await AddLocationAsync("EAST");
        var reader = await SignInAsync("reader", Role.Requester);
        var zone = await AddZoneAsync("East", east, Member);

        Assert.Equal(["places"], (await CreateAsync("Mixed", new { facilityId = other, locationId = east })).Fields);
        Assert.Equal(["places"], (await CreateAsync("Empty")).Fields);
        Assert.Equal(["name"], (await CreateAsync(" ", new { facilityId = other })).Fields);
        Assert.Equal(
            Refused("schedule.zone_name_taken"), (await CreateAsync("East", new { facilityId = other })).Refusal);
        Assert.Equal(["memberIds"], (await Planner.PutAsync(
            $"service-zones/{zone.Id}/members",
            new { version = zone.Version, memberIds = new[] { reader.Member } })).Fields);
        Assert.Equal(Refused("version.conflict"), (await Planner.PutAsync(
            $"service-zones/{zone.Id}/members",
            new { version = zone.Version - 1, memberIds = Array.Empty<Guid>() })).Refusal);

        Task<Answer> CreateAsync(string name, params object[] places) =>
            Planner.PostAsync("service-zones", new { name, places });
    }

    [Fact]
    public async Task APlannerChangesOnlyZonesOfTheOwnSites()
    {
        var other = await Admin.AddFacilityAsync("B2");
        var manager = await SignInAsync("manager", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1", manager.Member, other);
        var foreign = await AddZoneAsync("Site", null, Member);
        var both = await Planner.PostAsync("service-zones", new
        {
            name = "Both",
            places = new[] { new { facilityId = Organization.FacilityId }, new { facilityId = other } },
        });

        Assert.Equal(NotFound, (await ClearAsync(manager.Client, foreign)).Refusal);
        // The zone is visible, because one of its sites is theirs. A change would also reach the other site.
        Assert.Equal([both.Id], ItemsOf(await manager.Client.ReadAsync("service-zones"))
            .Select(row => row.GetProperty("id").GetGuid()));
        Assert.Equal(Forbidden, (await ClearAsync(manager.Client, both)).Refusal);
        Assert.Equal(Forbidden, (await Technician.GetAsync("service-zones")).Refusal);

        static Task<Answer> ClearAsync(OrganizationClient person, Answer zone) => person.PutAsync(
            $"service-zones/{zone.Id}/members", new { version = zone.Version, memberIds = Array.Empty<Guid>() });
    }
}
