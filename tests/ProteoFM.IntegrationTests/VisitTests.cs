using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class VisitTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private const string Positions = "org.visit_positions";
    private static readonly TimeSpan Stay = TimeSpan.FromMinutes(7);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddDayShiftAsync(Member);
    }

    /// <summary>M9-T: a refused position blocks nothing.</summary>
    [Fact]
    public async Task AVisitWithoutAPositionArrivesAndFinishes()
    {
        var work = await TakeCallAsync(Telephone with { Point = Gate });
        var visit = await PlanVisitAsync(work);
        Assert.Equal("Planned", TextOf(visit.Body, "state"));

        var arrived = await ArriveAsync(visit);
        Api.Clock.Advance(Stay);
        var finished = await FinishAsync(arrived, note: "Bulb changed.");

        Assert.Equal(("Arrived", "Finished"), (TextOf(arrived.Body, "state"), TextOf(finished.Body, "state")));
        Assert.Equal((7, "Bulb changed."), (finished.Body.GetProperty("minutes").GetInt32(), TextOf(finished.Body, "note")));
        var place = finished.Body.GetProperty("work");
        Assert.Equal(Gate.Latitude, place.GetProperty("point").GetProperty("latitude").GetDouble());
        Assert.Equal(0, await CountAsync(Positions));
    }

    /// <summary>M9-T: the end of a visit is not the end of the work.</summary>
    [Fact]
    public async Task FinishingAVisitLeavesTheWorkAndItsReviewAlone()
    {
        var work = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(work);
        await FinishAsync(await ArriveAsync(visit));

        var before = await ReadWorkAsync(work);
        Assert.Equal("Assigned", TextOf(before, "status"));
        Assert.True(IsEmpty(before, "submittedAt") && IsEmpty(before, "closedAt"));
        Assert.Equal(0, await CountAsync("org.time_entries"));

        await ActAsync(Technician, work, "start");
        var second = await PlanVisitAsync(work, startsAt: At(Tomorrow, Noon + Length));
        var arrived = await ArriveAsync(second);
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New bulb." });
        await FinishAsync(arrived);

        Assert.Equal("PendingReview", TextOf(await ReadWorkAsync(work), "status"));
        await ActAsync(Planner, work, "close");
        Assert.Equal("Closed", TextOf(await ReadWorkAsync(work), "status"));
    }

    /// <summary>E05-T: one position for one action, and nothing that goes on by itself.</summary>
    [Fact]
    public async Task EachActionKeepsAtMostOnePosition()
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone));
        var arrived = await ArriveAsync(visit, PositionNow());
        Assert.Equal(1, await CountAsync(Positions));

        Assert.Equal(Refused("visit.has_arrived"), (await TryArriveAsync(Technician, arrived, PositionNow())).Refusal);
        Api.Clock.Advance(Stay);
        var finished = await FinishAsync(arrived, PositionNow());

        Assert.Equal(
            Refused("visit.has_finished"), (await TryFinishAsync(Technician, finished, PositionNow())).Refusal);
        Assert.Equal(2, await CountAsync(Positions));
        Assert.Equal((1, 1), (await CountAsync(Positions, "step = 'Arrive'"), await CountAsync(Positions, "step = 'Finish'")));
    }

    [Fact]
    public async Task APositionThatCannotBeIsRefusedAndOneOfTheFutureIsOfNow()
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone));

        var refused = await TryArriveAsync(Technician, visit, PositionNow(latitude: 91));
        Assert.Equal("visit.wrong_position", CodeOf(refused, "position"));

        await ArriveAsync(visit, PositionNow() with { MeasuredAt = Api.Clock.GetUtcNow().AddHours(3) });
        Assert.Equal(1, await CountAsync(Positions, "measured_at <= (SELECT arrived_at FROM org.visits LIMIT 1)"));
    }

    [Fact]
    public async Task OnlyThePersonOfTheVisitArrivesAndFinishes()
    {
        var other = await SignInAsync("other", Role.Technician);
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone));

        Assert.Equal(Forbidden, (await TryArriveAsync(Planner, visit)).Refusal);
        Assert.Equal(NotFound, (await TryArriveAsync(other.Client, visit)).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"visits/{visit.Id}")).Refusal);
        Assert.Equal(Refused("visit.not_arrived"), (await TryFinishAsync(Technician, visit)).Refusal);
        var arrived = await ArriveAsync(visit);
        Assert.Equal(Refused("version.conflict"), (await TryFinishAsync(Technician, visit)).Refusal);
        Assert.Equal(Forbidden, (await TryFinishAsync(Planner, arrived)).Refusal);
    }

    [Fact]
    public async Task AVisitTakesTheBookingThatIsThereAndOnlyOnce()
    {
        var work = await TakeCallAsync(Telephone);
        var booking = await BookAsync(work, Member, At(Tomorrow, Noon));

        var visit = await PlanVisitAsync(work);

        Assert.Equal(booking.Id, visit.Body.GetProperty("bookingId").GetGuid());
        Assert.Equal(1, await CountAsync("org.bookings"));
        Assert.Equal(Refused("visit.already_planned"), (await TryPlanAsync(work)).Refusal);
    }

    [Fact]
    public async Task AVisitThatIsTakenBackCannotBegin()
    {
        var work = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(work);
        var released = await Planner.PostAsync(
            $"bookings/{visit.Body.GetProperty("bookingId").GetGuid()}/release",
            new { version = visit.Body.GetProperty("bookingVersion").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, released.Status);

        Assert.Equal(Refused("visit.is_cancelled"), (await TryArriveAsync(Technician, visit)).Refusal);
        Assert.Equal("Cancelled", TextOf(await Technician.ReadAsync($"visits/{visit.Id}"), "state"));
        Assert.Empty(ItemsOf(await Technician.ReadAsync("visits/mine")));
        Assert.Single(ItemsOf(await Technician.ReadAsync("visits/mine?view=Past")));
        await PlanVisitAsync(work);
    }

    [Fact]
    public async Task AnArrivedVisitKeepsItsBooking()
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone));
        await ArriveAsync(visit);
        var booking = $"bookings/{visit.Body.GetProperty("bookingId").GetGuid()}";
        var version = visit.Body.GetProperty("bookingVersion").GetInt32();

        Assert.Equal(
            Refused("visit.has_arrived"),
            (await Planner.PostAsync(
                $"{booking}/move", new { version, membershipId = Member, startsAt = At(Tomorrow, Noon + Length) })).Refusal);
        Assert.Equal(
            Refused("visit.has_arrived"), (await Planner.PostAsync($"{booking}/release", new { version })).Refusal);
    }

    [Fact]
    public async Task TheVisitGoesWithTheBookingToTheNextPerson()
    {
        var next = await SignInAsync("next", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, next.Member);
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone));
        var moved = await Planner.PostAsync($"bookings/{visit.Body.GetProperty("bookingId").GetGuid()}/move", new
        {
            version = visit.Body.GetProperty("bookingVersion").GetInt32(),
            membershipId = next.Member,
            startsAt = At(Tomorrow, Noon),
        });
        Assert.Equal(HttpStatusCode.OK, moved.Status);

        var own = Assert.Single(ItemsOf(await next.Client.ReadAsync("visits/mine")));

        Assert.Equal(visit.Id, IdOf(own));
        Assert.Empty(ItemsOf(await Technician.ReadAsync("visits/mine")));
        Assert.Equal(HttpStatusCode.OK, (await TryArriveAsync(next.Client, visit)).Status);
    }

    /// <summary>
    /// Who is no longer a technician begins no visit, also not one whose time is over. Who is there already can still end
    /// it, and the work is free for the next visit.
    /// </summary>
    [Fact]
    public async Task WhoIsNoLongerATechnicianBeginsNoVisit()
    {
        var next = await SignInAsync("next", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, next.Member);
        var (running, waiting) = (await TakeCallAsync(Telephone), await TakeCallAsync(Telephone));
        var missed = await PlanVisitAsync(await TakeCallAsync(Telephone), startsAt: At(Tomorrow, Eight));
        var present = await PlanVisitAsync(running, startsAt: At(Tomorrow, Noon));
        var later = await PlanVisitAsync(waiting, startsAt: At(Tomorrow.AddDays(1), Noon));
        await GoToAsync(At(Tomorrow, Noon));
        present = await ArriveAsync(present);

        var saved = await Planner.PutAsync($"members/{Member}/roles", new
        {
            version = 1,
            grants = new[] { new { role = "Requester", facilityId = Organization.FacilityId } },
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        await GoToAsync(At(Tomorrow, Noon + 1));

        Assert.Equal(Refused("visit.is_cancelled"), (await TryArriveAsync(Technician, later)).Refusal);
        Assert.Equal(Forbidden, (await TryArriveAsync(Technician, missed)).Refusal);
        Assert.Equal(1, await CountAsync("org.visits", "arrived_at IS NOT NULL"));
        await FinishAsync(present);
        await PlanVisitAsync(waiting, next.Member, At(Tomorrow.AddDays(1), Noon));
        await PlanVisitAsync(running, next.Member, At(Tomorrow.AddDays(1), Eight));
        Assert.Equal("Assigned", TextOf(await ReadWorkAsync(running), "status"));
    }

    /// <summary>The first booking is an assignment: the next person has not seen the work that somebody else began.</summary>
    [Fact]
    public async Task AVisitOfAnotherPersonAssignsTheWorkAgain()
    {
        var next = await SignInAsync("next", Role.Technician);
        await AddShiftAsync("Second", Eight, Four, next.Member);
        var call = await TakeCallAsync(Telephone with { Assignee = Member });
        await ActAsync(Technician, call, "start");

        await PlanVisitAsync(call, next.Member);

        var work = await ReadWorkAsync(call);
        Assert.Equal((next.Member, "Assigned"), (AssigneeOf(work), TextOf(work, "status")));
    }

    [Fact]
    public async Task AParallelArrivalCountsOnce()
    {
        var visit = await PlanVisitAsync(await TakeCallAsync(Telephone));

        var answers = await Task.WhenAll(
            TryArriveAsync(Technician, visit, PositionNow()), TryArriveAsync(Technician, visit, PositionNow()));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
        Assert.Equal(1, await CountAsync(Positions));
        var history = await Planner.ReadAsync($"work-orders/{WorkOf(visit.Body.GetProperty("work"))}/visits");
        Assert.Equal(1, history.GetArrayLength());
    }
}
