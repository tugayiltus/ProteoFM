using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class PatrolTests(DatabaseFixture database) : PatrolTestBase(database)
{
    /// <summary>The request carries nothing but the code, as a device sends it that shares no location.</summary>
    [Fact]
    public async Task APointIsConfirmedByItsLabelWhileTheLocationIsOff()
    {
        var patrol = await StartedPatrolAsync();

        await PassAsync(patrol, 0);

        var after = await PatrolAsync(patrol);
        var (gate, yard) = (PointsOf(after)[0], PointsOf(after)[1]);
        Assert.True(HasTime(gate, "visitedAt"));
        Assert.False(string.IsNullOrEmpty(TextOf(gate, "visitedByName")));
        Assert.False(HasTime(yard, "visitedAt"));
        Assert.Equal(PointIdOf(patrol, 1), after.GetProperty("nextCheckpointId").GetGuid());
        Assert.Equal(1, after.GetProperty("item").GetProperty("visited").GetInt32());

        // Neither the visit nor its record in the log has a place that somebody measured.
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'patrol.point_visited' "
            + "AND (details::text LIKE '%latitude%' OR details::text LIKE '%accuracy%')", Organization.Id));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'patrol.point_visited'",
            Organization.Id));
    }

    [Fact]
    public async Task TheLabelOfAnotherPlaceConfirmsNothing()
    {
        var patrol = await StartedPatrolAsync();

        Assert.Equal(WrongPlace, (await VisitAsync(Walker, patrol, 0, CodeOf(1))).Refusal);
        Assert.Equal(WrongPlace, (await VisitAsync(Walker, patrol, 0, "ABCDEFGHJKMN")).Refusal);
        Assert.Equal(["code"], (await VisitAsync(Walker, patrol, 0, " ")).Fields);

        Assert.False(HasTime(PointsOf(await PatrolAsync(patrol))[0], "visitedAt"));
    }

    [Fact]
    public async Task TheAddressesOfTheRoundsDoNotGetAroundTheLabel()
    {
        var patrol = await StartedPatrolAsync();
        var point = $"{Rounds}/{IdOf(patrol)}/checkpoints/{PointIdOf(patrol, 0)}";

        Assert.Equal(NotConfirmed, (await Walker.PostAsync($"{point}/open", new { })).Refusal);
        Assert.Equal(
            OnlyLeftOut,
            (await Walker.PostAsync($"{point}/settle", new { outcome = "NotApplicable", reason = "No need." })).Refusal);
    }

    [Fact]
    public async Task ARouteHasOnlyPlaces()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);

        var refused = await TryAddRouteAsync(
            Stop(Questions, Points[0]),
            new { assetId = asset.Id, procedureId = Questions, assigneeId = Technician.Member });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.Status);
        Assert.Equal(["checkpoints[1].locationId"], refused.Fields);
    }

    [Fact]
    public async Task RoutesAndPatrolsAreNotAmongTheInspections()
    {
        var patrol = await StartedPatrolAsync();
        var inspections = await AddProgramAsync(Daily(Stop(Questions)));

        var route = Assert.Single(ItemsOf(await Planner.ReadAsync(PatrolPrograms)));
        Assert.Equal("Night", TextOf(route, "shift"));
        Assert.Equal(inspections.Id, IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync(Programs)))));
        Assert.Equal(IdOf(patrol), IdOf(Assert.Single(ItemsOf(await Walker.ReadAsync($"{Patrols}?mine=true")))));
        Assert.Empty(ItemsOf(await Planner.ReadAsync(Rounds)));
        Assert.Equal(NotFound, (await Planner.GetAsync($"{PatrolPrograms}/{inspections.Id}")).Refusal);
    }

    [Fact]
    public async Task ChangingARouteLeavesItsPatrolsAlone()
    {
        var id = await AddRouteAsync();
        var patrol = (await Walker.PostAsync($"{PatrolPrograms}/{id}/rounds", new { })).Body;

        var changed = await Planner.PutAsync($"{PatrolPrograms}/{id}", new
        {
            version = 1,
            terms = Daily(Stop(Questions, Points[1])),
            patrol = new { shift = "Late" },
        });

        Assert.True(changed.Status == HttpStatusCode.OK, $"change: {changed.Status} {changed.Body}");
        Assert.Equal("Late", TextOf(changed.Body.GetProperty("patrol"), "shift"));
        var after = await PatrolAsync(patrol);
        Assert.Equal((2, "Night"), (PointsOf(after).Count, TextOf(after.GetProperty("item"), "shift")));
    }

    [Fact]
    public async Task WhoWalksDoesNotPlanRoutes() => Assert.Equal(
        Forbidden,
        (await Walker.PostAsync(PatrolPrograms, new
        {
            facilityId = Organization.FacilityId,
            terms = Daily(Stop(Questions, Points[0])),
            patrol = new { shift = "Night" },
        })).Refusal);
}
