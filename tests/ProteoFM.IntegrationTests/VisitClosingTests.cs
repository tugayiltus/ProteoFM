using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A visit that has begun, and a planner who wants to go on without its person.</summary>
public sealed class VisitClosingTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private const string Reason = "Does not work here any more.";

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddDayShiftAsync(Member);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APlannerEndsTheVisitOfSomebodyWhoIsGone(bool isDeactivated)
    {
        var work = await TakeCallAsync(Telephone);
        var visit = await ArriveAsync(await PlanVisitAsync(work), PositionNow());
        await EndRoleAsync(isDeactivated);

        var closed = await TryCloseAsync(Planner, visit, Reason);

        Assert.True(closed.Status == HttpStatusCode.OK, $"close: {closed.Status} {closed.Body}");
        Assert.Equal(
            ("Closed", "ByPlanner", Reason),
            (TextOf(closed.Body, "state"), TextOf(closed.Body, "closing"), TextOf(closed.Body, "closeReason")));
        Assert.False(IsEmpty(closed.Body, "closedByName") || IsEmpty(closed.Body, "closedAt"));
        // Nobody knows when the person left or where they were.
        Assert.True(IsEmpty(closed.Body, "finishedAt") && IsEmpty(closed.Body, "minutes"));
        Assert.Equal(1, await CountAsync("org.visit_positions"));
        Assert.Equal(1, await CountAsync("org.bookings", "released_at IS NOT NULL"));
        Assert.Equal(Refused("visit.is_closed"), (await TryCloseAsync(Planner, closed, Reason)).Refusal);

        var next = await SignInAsync("next", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, next.Member);
        var second = await PlanVisitAsync(work, next.Member);
        Assert.Equal(HttpStatusCode.OK, (await TryArriveAsync(next.Client, second)).Status);
    }

    [Fact]
    public async Task OnlyAPlannerWithAReasonEndsAVisitThatHasBegun()
    {
        var planned = await PlanVisitAsync(await TakeCallAsync(Telephone));
        Assert.Equal(Refused("visit.not_arrived"), (await TryCloseAsync(Planner, planned)).Refusal);
        var visit = await ArriveAsync(planned);

        Assert.Equal(["reason"], (await TryCloseAsync(Planner, visit, " ")).Fields);
        Assert.Equal(Forbidden, (await TryCloseAsync(Technician, visit)).Refusal);
        Assert.Equal(Refused("version.conflict"), (await TryCloseAsync(Planner, planned)).Refusal);
        var finished = await FinishAsync(visit);
        Assert.Equal(Refused("visit.has_finished"), (await TryCloseAsync(Planner, finished)).Refusal);
        Assert.Equal(0, await CountAsync("org.visits", "closed_at IS NOT NULL"));
    }

    [Fact]
    public async Task ClosingKeepsNoWordsAboutAPersonWhoWasCleared()
    {
        var visit = await ArriveAsync(await PlanVisitAsync(await TakeCallAsync(Telephone)));
        await Organization.ExecuteAsync(
            "UPDATE identity.memberships SET is_active = false, personal_data_cleared_at = now() WHERE id = $1", Member);

        var closed = await TryCloseAsync(Planner, visit, "Went home ill.");

        Assert.True(closed.Status == HttpStatusCode.OK, $"close: {closed.Status} {closed.Body}");
        Assert.Equal(1, await CountAsync("org.visits", "close_reason LIKE '#%'"));
    }

    /// <summary>Somebody is there, so nothing takes the work or its time away until the visit has ended.</summary>
    [Fact]
    public async Task TheWorkStaysWithThePersonWhoIsThere()
    {
        var next = await SignInAsync("next", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, next.Member);
        var work = await TakeCallAsync(Telephone);
        var visit = await ArriveAsync(await PlanVisitAsync(work));
        var refused = Refused("visit.has_arrived");

        Assert.Equal(refused, (await ReassignAsync(work, next.Member)).Refusal);
        Assert.Equal(refused, (await PostponeAsync(work)).Refusal);
        Assert.Equal(refused, (await Planner.PostAsync($"bookings/{visit.Body.GetProperty("bookingId").GetGuid()}/handover", new
        {
            version = visit.Body.GetProperty("bookingVersion").GetInt32(),
            membershipId = next.Member,
            startsAt = At(Tomorrow, Noon),
            reason = "End of the shift.",
        })).Refusal);
        Assert.Equal(1, await CountAsync("org.bookings", "released_at IS NULL"));
        Assert.Equal("Assigned", TextOf(await ReadWorkAsync(work), "status"));

        Assert.Equal(HttpStatusCode.OK, (await TryCloseAsync(Planner, visit)).Status);
        var given = await ReassignAsync(work, next.Member);
        Assert.True(given.Status == HttpStatusCode.OK, $"reassign: {given.Status} {given.Body}");
        Assert.Equal(HttpStatusCode.OK, (await PostponeAsync(work)).Status);
    }

    /// <summary>The delivery ends the work of the person and not their stay.</summary>
    [Fact]
    public async Task TheDeliveryKeepsTheTimeUntilTheVisitEnds()
    {
        var work = await TakeCallAsync(Telephone);
        var visit = await ArriveAsync(await PlanVisitAsync(work));
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New bulb." });
        Assert.Equal(1, await CountAsync("org.bookings", "released_at IS NULL"));

        await FinishAsync(visit);

        Assert.Equal(0, await CountAsync("org.bookings", "released_at IS NULL"));
    }

    private async Task EndRoleAsync(bool isDeactivated)
    {
        var saved = isDeactivated
            ? await Planner.PostAsync($"members/{Member}/deactivate", new { version = 1 })
            : await Planner.PutAsync($"members/{Member}/roles", new
            {
                version = 1,
                grants = new[] { new { role = "Requester", facilityId = Organization.FacilityId } },
            });
        Assert.True(saved.Status == HttpStatusCode.OK, $"member: {saved.Status} {saved.Body}");
    }

    private Task<Answer> ReassignAsync(Guid work, Guid member) =>
        CallStepAsync(work, "reassign", version => new { version, assigneeId = member, reason = "Closer." });

    private async Task<Answer> PostponeAsync(Guid work) => await Planner.PostAsync(
        $"work-orders/{work}/postpone", new { version = await WorkVersionAsync(work), until = At(Tomorrow, Noon) });
}
