using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class BookingTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    private static readonly (HttpStatusCode, string) OldVersion = (HttpStatusCode.Conflict, "version.conflict");

    [Fact]
    public async Task OfTwoOverlappingBookingsAtTheSameMomentOneIsStored()
    {
        await AddDayShiftAsync(Member);
        var works = new[] { await AddWorkAsync(), await AddWorkAsync() };

        var answers = await Task.WhenAll(
            TryBookAsync(works[0], Member, At(Tomorrow, Noon)), TryBookAsync(works[1], Member, At(Tomorrow, Noon + 30)));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        var refused = Assert.Single(answers, answer => answer.Status != HttpStatusCode.Created);
        Assert.Equal(Refused("schedule.overlap"), refused.Refusal);
        Assert.Equal(1, await CountAsync("org.bookings"));
        var states = new[] { await ReadWorkAsync(works[0]), await ReadWorkAsync(works[1]) };
        Assert.Equal(["Assigned", "Open"], states.Select(work => TextOf(work, "status")).Order());
        Assert.Single(states, work => AssigneeOf(work) == Member);
    }

    [Fact]
    public async Task OneBookingEndsWhereTheNextBegins()
    {
        await AddDayShiftAsync(Member);

        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon + Length));

        Assert.Equal((2 * Length, Four - Eight - (2 * Length)), await LoadAsync(Member, Tomorrow));
    }

    [Fact]
    public async Task OfTwoMovesTheFirstStays()
    {
        var second = await SignInAsync("second", Role.Technician);
        var manager = await SignInAsync("manager", Role.Planner);
        await AddDayShiftAsync(Member, second.Member);
        var work = await AddWorkAsync();
        var booking = await BookAsync(work, Member, At(Tomorrow, Noon));

        var first = await MoveAsync(Planner, booking, second.Member, At(Tomorrow, Eight));
        var late = await MoveAsync(manager.Client, booking, Member, At(Tomorrow, Eight + Length));

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal(OldVersion, late.Refusal);
        // What the late manager loads now is the move of the first one.
        var present = await manager.Client.ReadAsync($"bookings/{booking.Id}");
        Assert.Equal(second.Member, present.GetProperty("membershipId").GetGuid());
        Assert.Equal(At(Tomorrow, Eight), present.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(second.Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
        Assert.Equal((Length, Four - Eight - Length), await LoadAsync(second.Member, Tomorrow));
    }

    [Fact]
    public async Task TwoMovesAtTheSameMomentLeaveOne()
    {
        await AddDayShiftAsync(Member);
        var booking = await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));

        var answers = await Task.WhenAll(
            MoveAsync(Planner, booking, Member, At(Tomorrow, Eight)),
            MoveAsync(Planner, booking, Member, At(Tomorrow, Eight + Length)));

        var done = Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(OldVersion, Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK).Refusal);
        var present = await Planner.ReadAsync($"bookings/{booking.Id}");
        Assert.Equal(
            done.Body.GetProperty("startsAt").GetDateTimeOffset(), present.GetProperty("startsAt").GetDateTimeOffset());
    }

    /// <summary>Another time leaves the person alone. Another person gets the work in the state in which it is.</summary>
    [Fact]
    public async Task AMoveDoesNotChangeTheStateOfTheWork()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var work = await AddWorkAsync();
        var booking = await BookAsync(work, Member, At(Tomorrow, Noon));
        await ActAsync(Technician, work, "start");

        var later = await MoveAsync(Planner, booking, Member, At(Tomorrow, Noon + Length));
        Assert.Equal(HttpStatusCode.OK, later.Status);
        Assert.Equal("InProgress", TextOf(await ReadWorkAsync(work), "status"));

        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(Planner, later, second.Member, At(Tomorrow, Eight))).Status);
        var present = await ReadWorkAsync(work);
        Assert.Equal("InProgress", TextOf(present, "status"));
        Assert.Equal(second.Member, AssigneeOf(present));
    }

    /// <summary>The first booking for another person is an assignment: that person has not seen the work yet.</summary>
    [Fact]
    public async Task AFirstBookingForAnotherPersonStartsLikeAnAssignment()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var work = await AddWorkAsync(assignee: Member);
        await ActAsync(Technician, work, "start");
        Assert.Equal(1, await CountAsync("org.time_entries", "ended_at IS NULL"));

        await BookAsync(work, second.Member, At(Tomorrow, Noon));

        var present = await ReadWorkAsync(work);
        Assert.Equal("Assigned", TextOf(present, "status"));
        Assert.Equal(second.Member, AssigneeOf(present));
        Assert.Equal(0, await CountAsync("org.time_entries", "ended_at IS NULL"));
        Assert.Equal(1, await CountAsync("org.time_entries"));
    }

    [Fact]
    public async Task AFirstBookingForTheSamePersonLeavesTheState()
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync(assignee: Member);
        await ActAsync(Technician, work, "start");

        await BookAsync(work, Member, At(Tomorrow, Noon));

        Assert.Equal("InProgress", TextOf(await ReadWorkAsync(work), "status"));
        Assert.Equal(1, await CountAsync("org.time_entries", "ended_at IS NULL"));
    }

    [Theory]
    [InlineData("schedule.outside_shift")]
    [InlineData("schedule.absent")]
    [InlineData("schedule.overlap")]
    [InlineData("schedule.no_skill")]
    [InlineData("schedule.no_work_type")]
    [InlineData("schedule.no_permission")]
    public async Task ABookingThatDoesNotFitIsRefusedAndLeavesTheWork(string code)
    {
        var person = code == "schedule.no_permission"
            ? (await SignInAsync("reader", Role.Requester)).Member
            : Member;
        await AddDayShiftAsync(Member);
        var minute = Noon;
        switch (code)
        {
            case "schedule.outside_shift":
                minute = Four - (Length / 2);
                break;
            case "schedule.absent":
                var absent = await Planner.PostAsync(
                    $"workforce/{Member}/absences",
                    new { startsAt = At(Tomorrow, Noon + 30), endsAt = At(Tomorrow, Noon + 90) });
                Assert.Equal(HttpStatusCode.OK, absent.Status);
                break;
            case "schedule.overlap":
                await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon + 30));
                break;
            case "schedule.no_skill":
                await AddSkillAsync();
                break;
            case "schedule.no_work_type":
                var other = (Guid)(await Organization.ExecuteAsync(
                    "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection'", Organization.Id))!;
                await SetProfileAsync(Member, [], other);
                break;
        }

        var work = await AddWorkAsync();
        var preview = await Planner.PostAsync(
            "bookings/preview", new { workOrderId = work, membershipId = person, startsAt = At(Tomorrow, minute) });
        var refused = await TryBookAsync(work, person, At(Tomorrow, minute));

        Assert.Equal(code, TextOf(preview.Body, "refusal"));
        Assert.Equal(Refused(code), refused.Refusal);
        var present = await ReadWorkAsync(work);
        Assert.Equal("Open", TextOf(present, "status"));
        Assert.Null(AssigneeOf(present));
    }

    [Fact]
    public async Task WorkWithoutAnEstimateNeedsALength()
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync(minutes: null);

        var refused = await TryBookAsync(work, Member, At(Tomorrow, Noon));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "schedule.estimate_missing"), refused.Refusal);

        var booked = await BookAsync(work, Member, At(Tomorrow, Noon), 45);
        Assert.Equal(At(Tomorrow, Noon + 45), booked.Body.GetProperty("endsAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task APreviewShowsTheLoadBeforeAndAfterAndChangesNothing()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var work = await AddWorkAsync();
        var booking = await BookAsync(work, Member, At(Tomorrow, Noon));

        var preview = (await Planner.PostAsync("bookings/preview", new
        {
            workOrderId = work,
            membershipId = second.Member,
            startsAt = At(Tomorrow, Eight),
        })).Body;

        const int Free = Four - Eight;
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("refusal").ValueKind);
        Assert.Equal((Length, Free - Length), LoadOf(preview.GetProperty("source")));
        Assert.Equal((0, Free), LoadOf(preview.GetProperty("sourceAfter")));
        Assert.Equal((0, Free), LoadOf(preview.GetProperty("target")));
        Assert.Equal((Length, Free - Length), LoadOf(preview.GetProperty("targetAfter")));
        Assert.Equal(booking.Version, (await Planner.ReadAsync($"bookings/{booking.Id}")).GetProperty("version").GetInt32());
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
    }

    [Fact]
    public async Task ARepeatWithTheSameKeyBooksOnce()
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        var body = new
        {
            workOrderId = work,
            workOrderVersion = await WorkVersionAsync(work),
            membershipId = Member,
            startsAt = At(Tomorrow, Noon),
        };

        var first = await Planner.PostAsync("bookings", body, "book-once");
        await Planner.PostAsync("bookings", body, "book-once");

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal(1, await CountAsync("org.bookings"));
        Assert.Equal(1, await CountAsync("platform.audit_events", "action = 'work_order.scheduled'"));
    }

    [Fact]
    public async Task WorkHasOneTimeUntilItIsGivenBack()
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        var booking = await BookAsync(work, Member, At(Tomorrow, Noon));
        Assert.Equal(
            Refused("schedule.already_booked"), (await TryBookAsync(work, Member, At(Tomorrow, Eight))).Refusal);

        var released = await Planner.PostAsync($"bookings/{booking.Id}/release", new { version = booking.Version });

        Assert.Equal(HttpStatusCode.OK, released.Status);
        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
        // The person keeps the work, so it waits for a new time.
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(work, WorkOf(Assert.Single(await ReadPoolAsync("&kind=Unscheduled"))));
        Assert.Equal(HttpStatusCode.Created, (await TryBookAsync(work, Member, At(Tomorrow, Eight))).Status);
    }

    [Fact]
    public async Task OnlyAPlannerOfTheSiteBooks()
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync(assignee: Member);
        var body = new
        {
            workOrderId = work,
            workOrderVersion = await WorkVersionAsync(work),
            membershipId = Member,
            startsAt = At(Tomorrow, Noon),
        };
        var stranger = await TestOrganization.CreateAsync(Database);
        var foreign = new OrganizationClient(await Api.SignInAsync(stranger), stranger);

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await Technician.PostAsync("bookings", body)).Refusal);
        Assert.Equal(NotFound, (await foreign.PostAsync("bookings", body)).Refusal);

        var booking = await BookAsync(work, Member, At(Tomorrow, Noon));
        Assert.Equal(NotFound, (await MoveAsync(foreign, booking, Member, At(Tomorrow, Eight))).Refusal);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await MoveAsync(Technician, booking, Member, At(Tomorrow, Eight))).Refusal);
        Assert.Equal(1, await CountAsync("org.bookings", $"starts_at = '{At(Tomorrow, Noon):O}'"));
    }
}
