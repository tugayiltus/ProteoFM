using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The schedule keeps the rule of sensitive categories: only their teams see the work and get it.
/// Runs alone, because the sweep takes the sites of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class SensitiveScheduleTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    private const string Title = "Locker was opened";

    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    /// <summary>A planner of the team, a planner outside of it and a technician of the team. "Member" stands outside.</summary>
    private Person handler = null!;
    private Person outsider = null!;
    private Person insider = null!;
    private Guid team;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        handler = await SignInAsync("handler", Role.Planner);
        outsider = await SignInAsync("outsider", Role.Planner);
        insider = await SignInAsync("insider", Role.Technician);
        team = await CreateTeamAsync(handler.Member, insider.Member);
    }

    [Fact]
    public async Task APlannerOutsideOfTheTeamSeesOnlyThatThePersonIsBusy()
    {
        await CloseAsync();
        await AddDayShiftAsync(insider.Member);
        var waiting = await AddAsync();
        var booked = await AddAsync();
        await GiveTimeAsync(booked, insider.Member);
        var pool = $"work-schedule/pool?facilityId={Organization.FacilityId}";
        var capacity = $"work-schedule/capacity?facilityId={Organization.FacilityId}&from={Text(Tomorrow)}&days=1";

        // The same addresses name the work to the team. Otherwise an empty answer would prove nothing.
        Assert.Equal(waiting, WorkOf(Assert.Single(ItemsOf(await handler.Client.ReadAsync(pool)))));
        Assert.Equal(booked, WorkOf(BookingIn(await handler.Client.ReadAsync(capacity))));

        // The administrator is outside, too.
        foreach (var person in new[] { outsider.Client, Planner })
        {
            var hidden = await person.ReadAsync(pool);
            Assert.Empty(ItemsOf(hidden));
            Assert.Equal(0, hidden.GetProperty("total").GetInt32());

            var seen = await person.ReadAsync(capacity);
            var booking = BookingIn(seen);
            Assert.Equal(At(Tomorrow, Noon), booking.GetProperty("startsAt").GetDateTimeOffset());
            Assert.Equal(JsonValueKind.Null, booking.GetProperty("work").ValueKind);
            Assert.DoesNotContain(Title, seen.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain(booked.ToString(), seen.GetRawText(), StringComparison.Ordinal);
        }

        Assert.Equal((Length, Four - Eight - Length), await LoadAsync(insider.Member, Tomorrow));
    }

    [Fact]
    public async Task APlannerOutsideOfTheTeamOpensAndChangesNoBooking()
    {
        await CloseAsync();
        await AddDayShiftAsync(Member, insider.Member);
        await SetModeAsync("Proposal");
        var waiting = await AddAsync();
        var booked = await AddAsync();
        var booking = await GiveTimeAsync(booked, insider.Member);
        var later = At(Tomorrow, Noon + Length);
        Assert.Equal(HttpStatusCode.OK, (await handler.Client.GetAsync($"bookings/{booking.Id}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await handler.Client.GetAsync($"work-orders/{booked}/handovers")).Status);

        Answer[] answers =
        [
            await outsider.Client.GetAsync($"bookings/{booking.Id}"),
            await outsider.Client.GetAsync($"work-orders/{booked}/handovers"),
            await MoveAsync(outsider.Client, booking, insider.Member, later),
            await outsider.Client.PostAsync($"bookings/{booking.Id}/release", new { version = booking.Version }),
            await outsider.Client.PostAsync("bookings", await BookingOfAsync(waiting, insider.Member, later)),
            await outsider.Client.PostAsync("dispatch/preview", QuestionOf(waiting)),
        ];
        Assert.All(answers, answer => Assert.Equal(NotFound, answer.Refusal));

        var row = await DispatchAsync(outsider.Client, waiting, insider.Member);
        Assert.Equal("not_found", TextOf(row, "code"));
        Assert.Equal(1, await CountAsync("org.bookings"));
        Assert.Equal(1, await BookedAsync(booked));
    }

    [Fact]
    public async Task ATechnicianOutsideOfTheTeamIsNotBookedByHand()
    {
        await CloseAsync();
        await AddDayShiftAsync(Member, insider.Member);
        var work = await AddAsync();

        var refused = await handler.Client.PostAsync("bookings", await BookingOfAsync(work, Member, At(Tomorrow, Noon)));
        Assert.Equal(Refused("schedule.no_permission"), refused.Refusal);

        var booking = await GiveTimeAsync(work, insider.Member);
        Assert.Equal(
            Refused("schedule.no_permission"),
            (await MoveAsync(handler.Client, booking, Member, At(Tomorrow, Noon))).Refusal);
        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
        Assert.Equal(insider.Member, AssigneeOf(await ReadAsync(work)));
    }

    [Fact]
    public async Task ATechnicianOutsideOfTheTeamIsNotBookedByDispatch()
    {
        await CloseAsync();
        // Only the person outside of the team has time.
        await AddDayShiftAsync(Member);
        await SetModeAsync("Proposal");
        var work = await AddAsync();

        var none = await ProposalAsync(work);
        Assert.Equal("schedule.no_time", TextOf(none, "refusal"));
        Assert.Equal(JsonValueKind.Null, none.GetProperty("person").ValueKind);
        // Somebody who writes another person into the plan gets the same refusal as by hand.
        Assert.Equal(
            "schedule.no_permission", TextOf(await DispatchAsync(handler.Client, work, Member), "code"));
        Assert.Equal(0, await CountAsync("org.bookings"));

        await AddShiftAsync("Team", Eight, Four, insider.Member);
        var proposal = await ProposalAsync(work);
        Assert.Equal(insider.Member, proposal.GetProperty("person").GetProperty("id").GetGuid());
        Assert.Null(TextOf(await DispatchAsync(handler.Client, work, insider.Member), "code"));
        Assert.Equal(insider.Member, AssigneeOf(await ReadAsync(work)));
    }

    [Fact]
    public async Task TheAssistantGivesTheWorkOnlyToTheTeam()
    {
        await CloseAsync();
        // Only the person outside of the team has time.
        await AddDayShiftAsync(Member);
        var work = await AddAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        Assert.Null(AssigneeOf(await ReadAsync(work)));
        Assert.Equal(0, await CountAsync("org.bookings"));
        var row = Assert.Single(ItemsOf(await handler.Client.ReadAsync(
            $"work-schedule/pool?facilityId={Organization.FacilityId}")));
        Assert.Equal((work, "schedule.no_time"), (WorkOf(row), TextOf(row, "checkCode")));

        await AddShiftAsync("Team", Eight, Four, insider.Member);
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        await AssignAutomaticallyAsync();

        Assert.Equal(insider.Member, AssigneeOf(await ReadAsync(work)));
        Assert.Equal(1, await BookedAsync(work));
    }

    [Fact]
    public async Task ACategoryThatBecomesSensitiveReleasesTheBookingOfOthers()
    {
        await AddDayShiftAsync(Member, insider.Member);
        var foreign = await AddAsync();
        var own = await AddAsync();
        await GiveTimeAsync(foreign, Member);
        await GiveTimeAsync(own, insider.Member);

        await CloseAsync();

        Assert.Equal((0, 1), (await BookedAsync(foreign), await BookedAsync(own)));
        var work = await ReadAsync(foreign);
        Assert.Null(AssigneeOf(work));
        Assert.Equal("Open", TextOf(work, "status"));
        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
        // The time is free for other work at once.
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
    }

    [Fact]
    public async Task WhoLeavesTheTeamLosesTheBooking()
    {
        await CloseAsync();
        await AddDayShiftAsync(insider.Member);
        var work = await AddAsync();
        await GiveTimeAsync(work, insider.Member);

        await SetTeamAsync(team, handler.Member);

        Assert.Equal(0, await BookedAsync(work));
        Assert.Null(AssigneeOf(await ReadAsync(work)));
        Assert.Equal((0, Four - Eight), await LoadAsync(insider.Member, Tomorrow));
    }

    /// <summary>An edit takes the work from nobody. The planner takes the person away first, and that releases the time.</summary>
    [Fact]
    public async Task BookedWorkGetsIntoTheCategoryOnlyWithoutAPersonFromOutside()
    {
        await CloseAsync();
        await AddDayShiftAsync(Member, insider.Member);
        var foreign = await AddWorkAsync();
        var own = await AddWorkAsync();
        await BookAsync(foreign, Member, At(Tomorrow, Noon));
        await BookAsync(own, insider.Member, At(Tomorrow, Noon));

        Assert.Equal(WrongTarget, (await PutIntoCategoryAsync(foreign)).Refusal);
        Assert.Equal(1, await BookedAsync(foreign));

        await AssignAsync(foreign, null);
        Assert.Equal(0, await BookedAsync(foreign));
        Assert.Equal(HttpStatusCode.OK, (await PutIntoCategoryAsync(foreign)).Status);

        Assert.Equal(HttpStatusCode.OK, (await PutIntoCategoryAsync(own)).Status);
        Assert.Equal(1, await BookedAsync(own));
    }

    private async Task CloseAsync()
    {
        var closed = await MakeSensitiveAsync(Category, team);
        Assert.True(closed.Status == HttpStatusCode.OK, $"category: {closed.Status} {closed.Body}");
    }

    /// <summary>Work of the category that waits for a person.</summary>
    private async Task<Guid> AddAsync()
    {
        var created = await handler.Client.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            categoryId = Category,
            priority = "Medium",
            title = Title,
            description = "In the changing room.",
            estimateMinutes = Length,
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"work: {created.Status} {created.Body}");
        return created.Id;
    }

    private Task<JsonElement> ReadAsync(Guid work) => handler.Client.ReadAsync($"work-orders/{work}");

    private async Task<int> VersionOfAsync(Guid work) => (await ReadAsync(work)).GetProperty("version").GetInt32();

    private async Task<object> BookingOfAsync(Guid work, Guid member, DateTimeOffset startsAt) => new
    {
        workOrderId = work,
        workOrderVersion = await VersionOfAsync(work),
        membershipId = member,
        startsAt,
    };

    /// <summary>The planner of the team books noon of tomorrow.</summary>
    private async Task<Answer> GiveTimeAsync(Guid work, Guid member)
    {
        var booked = await handler.Client.PostAsync("bookings", await BookingOfAsync(work, member, At(Tomorrow, Noon)));
        Assert.True(booked.Status == HttpStatusCode.Created, $"booking: {booked.Status} {booked.Body}");
        return booked;
    }

    private Task<long> BookedAsync(Guid work) =>
        CountAsync("org.bookings", $"work_order_id = '{work}' AND released_at IS NULL");

    private static JsonElement BookingIn(JsonElement capacity) => Assert.Single(
        ItemsOf(capacity).SelectMany(person => person.GetProperty("bookings").EnumerateArray()));

    private object QuestionOf(Guid work) => new { facilityId = Organization.FacilityId, workOrderIds = new[] { work } };

    private async Task<JsonElement> ProposalAsync(Guid work)
    {
        var plan = await handler.Client.PostAsync("dispatch/preview", QuestionOf(work));
        Assert.True(plan.Status == HttpStatusCode.OK, $"preview: {plan.Status} {plan.Body}");
        return Assert.Single(ItemsOf(plan.Body));
    }

    /// <summary>Gives out one piece of work for noon of tomorrow, and returns the result of its row.</summary>
    private async Task<JsonElement> DispatchAsync(OrganizationClient planner, Guid work, Guid member)
    {
        var policy = await Planner.ReadAsync($"assignment-policies/{Organization.FacilityId}");
        var answer = await planner.PostAsync("dispatch", new
        {
            facilityId = Organization.FacilityId,
            policyVersion = policy.GetProperty("version").GetInt32(),
            items = new[]
            {
                new
                {
                    id = work,
                    version = await VersionOfAsync(work),
                    membershipId = member,
                    startsAt = At(Tomorrow, Noon),
                    minutes = Length,
                },
            },
        });
        Assert.True(answer.Status == HttpStatusCode.OK, $"dispatch: {answer.Status} {answer.Body}");
        return Assert.Single(answer.Body.EnumerateArray());
    }

    private async Task<Answer> PutIntoCategoryAsync(Guid work) =>
        await handler.Client.PutAsync($"work-orders/{work}", new
        {
            version = await VersionOfAsync(work),
            categoryId = Category,
            workTypeId = WorkType,
            priority = "Medium",
            title = Title,
            description = "In the changing room.",
            estimateMinutes = Length,
        });
}
