using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A leave from the request to its end, with the work that it gets in the way of.</summary>
public sealed class LeaveRequestTests(DatabaseFixture database) : PlanningTestBase(database)
{
    private const int Day = Four - Eight;

    [Fact]
    public async Task WhenTheOnlyQualifiedPersonAsksTheCriticalWorkIsVisible()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var skill = await AddQualifiedSkillAsync();
        await QualifyAsync(Member, skill);
        var booked = await AddWorkAsync();
        var booking = await BookAsync(booked, Member, At(Tomorrow, Eight));
        var waiting = await AddPlacedWorkAsync(dueAt: At(Tomorrow, Noon));
        await AddPlacedWorkAsync(dueAt: At(Tomorrow.AddDays(2), Noon));

        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        var alone = await ReadImpactAsync(leave.Id);

        Assert.Equal((2, 2), TotalsOf(alone));
        Assert.Equal([booked, waiting], ConflictsOf(alone).Select(WorkOf));
        Assert.All(ConflictsOf(alone), row =>
        {
            Assert.True(row.GetProperty("isCritical").GetBoolean());
            Assert.Empty(DeputiesOf(row));
        });
        Assert.Equal(booking.Id, ConflictsOf(alone)[0].GetProperty("bookingId").GetGuid());

        // With a second qualified person the same work has a deputy, and the open work is no matter of this leave.
        await QualifyAsync(second.Member, skill);
        var covered = await ReadImpactAsync(leave.Id);

        Assert.Equal((1, 0), TotalsOf(covered));
        Assert.Equal([second.Member], DeputiesOf(Assert.Single(ConflictsOf(covered))));
    }

    [Fact]
    public async Task ADeputyIsFreeQualifiedAndNotAwayAtTheTime()
    {
        var busy = await SignInAsync("busy", Role.Technician);
        var away = await SignInAsync("away", Role.Technician);
        var free = await SignInAsync("free", Role.Technician);
        await AddDayShiftAsync(Member, busy.Member, away.Member, free.Member);
        await BookAsync(await AddWorkAsync(), busy.Member, At(Tomorrow, Noon));
        await ApproveAsync(await AskForLeaveAsync(away.Client, Tomorrow, Tomorrow));
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));

        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        var conflict = Assert.Single(ConflictsOf(await ReadImpactAsync(leave.Id)));
        Assert.Equal([free.Member], DeputiesOf(conflict));
        Assert.Equal(1, conflict.GetProperty("deputyCount").GetInt32());
    }

    [Fact]
    public async Task AWaitingRequestDoesNotChangeTheShift()
    {
        await AddDayShiftAsync(Member);

        await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow));
        Assert.Equal(0, await CountAsync("org.absences"));
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
        Assert.Empty(await ReadAffectedAsync());
    }

    [Fact]
    public async Task TheApprovalLooksAtTheWorkAgainAndMovesNothing()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var early = await AddWorkAsync();
        var first = await BookAsync(early, Member, At(Tomorrow, Eight));
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        Assert.Equal((1, 0), TotalsOf(await ReadImpactAsync(leave.Id)));

        // This booking came after the planner had looked.
        var late = await AddWorkAsync();
        await BookAsync(late, Member, At(Tomorrow, Noon));
        var approved = await ApproveAsync(leave);

        Assert.Equal([early, late], ConflictsOf(approved).Select(WorkOf));
        Assert.All(ConflictsOf(approved), row => Assert.Equal([second.Member], DeputiesOf(row)));
        Assert.Equal((2 * Length, 0), await LoadAsync(Member, Tomorrow));
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(early)));
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(late)));
        Assert.Equal(
            [(early, Member, "schedule.absent"), (late, Member, "schedule.absent")], await ReadAffectedAsync());
        Assert.Equal(
            Refused("schedule.absent"),
            (await TryBookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon + 120))).Refusal);

        Assert.Equal(
            HttpStatusCode.OK, (await MoveAsync(Planner, first, second.Member, At(Tomorrow, Eight))).Status);
        Assert.Equal([(late, Member, "schedule.absent")], await ReadAffectedAsync());
        Assert.Equal((1, 0), TotalsOf(await ReadImpactAsync(leave.Id)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellingGivesTheTimeBack(bool isApproved)
    {
        await AddDayShiftAsync(Member);
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow.AddDays(1));
        var version = leave.Version;
        if (isApproved)
        {
            version = (await ApproveAsync(leave)).GetProperty("leave").GetProperty("version").GetInt32();
            Assert.Equal((0, 0), await LoadAsync(Member, Tomorrow));
            Assert.Equal((0, 0), await LoadAsync(Member, Tomorrow.AddDays(1)));
            Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow.AddDays(2)));
        }

        var cancelled = await CancelAsync(version);

        Assert.Equal((HttpStatusCode.OK, "Cancelled"), (cancelled.Status, TextOf(cancelled.Body, "status")));
        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow));
        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow.AddDays(1)));
        Assert.Equal(0, await CountAsync("org.absences"));
        Assert.Equal(Refused("schedule.leave_closed"), (await CancelAsync(cancelled.Version)).Refusal);
        // The days are open for a new request.
        await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        Task<Answer> CancelAsync(int present) =>
            Technician.PostAsync($"leave-requests/{leave.Id}/cancel", new { version = present });
    }

    [Fact]
    public async Task ARejectedRequestLeavesThePlan()
    {
        await AddDayShiftAsync(Member);
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        var decided = await DecideAsync(Planner, leave, isApproved: false);

        Assert.Equal("Rejected", TextOf(decided.Body.GetProperty("leave"), "status"));
        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow));
        Assert.Equal(
            Refused("schedule.leave_closed"),
            (await DecideAsync(
                Planner, leave with { Body = decided.Body.GetProperty("leave") }, isApproved: true)).Refusal);
    }

    [Fact]
    public async Task ALeaveWhoseAbsenceThePlannerRemovesIsNotApprovedAnyMore()
    {
        await AddDayShiftAsync(Member);
        await ApproveAsync(await AskForLeaveAsync(Technician, Tomorrow, Tomorrow));
        var absence = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.absences WHERE tenant_id = $1", Organization.Id))!;

        Assert.Equal(HttpStatusCode.OK, (await Planner.DeleteAsync($"workforce/{Member}/absences/{absence}")).Status);

        var own = Assert.Single(ItemsOf(await Technician.ReadAsync("leave-requests/mine")));
        Assert.Equal("Cancelled", TextOf(own, "status"));
        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow));
    }

    [Fact]
    public async Task DaysThatDoNotFitAreRefused()
    {
        await AskForLeaveAsync(Technician, Tomorrow, Tomorrow.AddDays(3));

        Assert.Equal(Refused("schedule.leave_overlap"), (await AskAsync(Tomorrow.AddDays(3), Tomorrow.AddDays(5))).Refusal);
        Assert.Equal(["lastDay"], (await AskAsync(Tomorrow, Today)).Fields);
        Assert.Equal(["lastDay"], (await AskAsync(Today.AddDays(-5), Today.AddDays(-3))).Fields);
        Assert.Equal(["lastDay"], (await AskAsync(Today, Today.AddDays(366))).Fields);
        Assert.Equal(["firstDay"], (await AskAsync(Today.AddYears(3), Today.AddYears(3))).Fields);

        Task<Answer> AskAsync(DateOnly firstDay, DateOnly lastDay) =>
            Technician.PostAsync("leave-requests", new { firstDay, lastDay });
    }

    [Fact]
    public async Task ThePersonAsksAndAPlannerOfTheSiteDecides()
    {
        var second = await SignInAsync("second", Role.Technician);
        var other = await Admin.AddFacilityAsync("B2");
        var manager = await SignInAsync("manager", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1", manager.Member, other);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1",
            Member, Organization.FacilityId);
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        var path = $"leave-requests/{leave.Id}";
        var list = $"leave-requests?facilityId={Organization.FacilityId}&status=Waiting";

        Assert.Equal(Forbidden, (await manager.Client.PostAsync(
            "leave-requests", new { firstDay = Tomorrow, lastDay = Tomorrow })).Refusal);
        Assert.Equal(Forbidden, (await DecideAsync(Technician, leave, isApproved: true)).Refusal);
        Assert.Equal(Forbidden, (await Technician.GetAsync($"{path}/impact")).Refusal);
        Assert.Equal(Forbidden, (await Technician.GetAsync(list)).Refusal);
        Assert.Equal(NotFound, (await DecideAsync(manager.Client, leave, isApproved: true)).Refusal);
        Assert.Equal(NotFound, (await manager.Client.GetAsync($"{path}/impact")).Refusal);
        Assert.Equal(Forbidden, (await manager.Client.GetAsync(list)).Refusal);
        Assert.Equal(
            NotFound, (await second.Client.PostAsync($"{path}/cancel", new { version = leave.Version })).Refusal);
        Assert.Empty(ItemsOf(await second.Client.ReadAsync("leave-requests/mine")));
        Assert.Equal(
            Refused("version.conflict"),
            (await Planner.PostAsync($"{path}/decision", new { version = leave.Version + 1, isApproved = true })).Refusal);

        Assert.Equal(leave.Id, Assert.Single(ItemsOf(await Planner.ReadAsync(list))).GetProperty("id").GetGuid());
        await ApproveAsync(leave);
        Assert.Empty(ItemsOf(await Planner.ReadAsync(list)));
    }

    [Fact]
    public async Task APlannerDecidesAboutTheOwnLeaveOnlyWhenNobodyElseCan()
    {
        var both = await SignInAsync("both", Role.Planner);
        await Organization.GrantAsync(both.Member, Organization.FacilityId, Role.Technician);
        var leave = await AskForLeaveAsync(both.Client, Tomorrow, Tomorrow);

        Assert.Equal(Refused("schedule.own_leave"), (await DecideAsync(both.Client, leave, isApproved: true)).Refusal);
        Assert.Equal(Refused("schedule.own_leave"), (await DecideAsync(both.Client, leave, isApproved: false)).Refusal);
        Assert.Equal(0, await CountAsync("org.absences"));

        // The planner of another site cannot decide, so that person does not count.
        var elsewhere = await SignInAsync("elsewhere", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1", elsewhere.Member,
            await Admin.AddFacilityAsync("B2"));
        await LeaveOnlyAsync(both.Member, elsewhere.Member);
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(both.Client, leave, isApproved: true)).Status);
        Assert.Equal(1, await CountAsync("org.absences"));
    }

    /// <summary>An absence that somebody writes for themselves would go around the decision about their leave.</summary>
    [Fact]
    public async Task APlannerWritesTheOwnAbsenceOnlyWhenNobodyElseCan()
    {
        var both = await SignInAsync("both", Role.Planner);
        await Organization.GrantAsync(both.Member, Organization.FacilityId, Role.Technician);
        var path = $"workforce/{both.Member}/absences";
        var noon = new { startsAt = At(Tomorrow, Noon), endsAt = At(Tomorrow, Four) };

        Assert.Equal(Refused("schedule.own_leave"), (await both.Client.PostAsync(path, noon)).Refusal);
        Assert.Equal(0, await CountAsync("org.absences"));

        // Somebody else writes it, and the person cannot take that back alone.
        var added = await Planner.PostAsync(path, noon);
        Assert.True(added.Status == HttpStatusCode.OK, $"absence: {added.Status} {added.Body}");
        var absence = Assert.Single(added.Body.GetProperty("absences").EnumerateArray()).GetProperty("id").GetGuid();
        Assert.Equal(Refused("schedule.own_leave"), (await both.Client.DeleteAsync($"{path}/{absence}")).Refusal);
        Assert.Equal(1, await CountAsync("org.absences"));
        Assert.Equal(
            HttpStatusCode.OK, (await both.Client.PostAsync($"workforce/{Member}/absences", noon)).Status);

        await LeaveOnlyAsync(both.Member);
        Assert.Equal(HttpStatusCode.OK, (await both.Client.DeleteAsync($"{path}/{absence}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await both.Client.PostAsync(path, noon)).Status);
        Assert.Equal(1, await CountAsync("org.absences", $"membership_id = '{both.Member}'"));
    }

    [Fact]
    public async Task APlannerTakesBackTheOwnApprovedLeaveWithoutAnother()
    {
        var both = await SignInAsync("both", Role.Planner);
        await Organization.GrantAsync(both.Member, Organization.FacilityId, Role.Technician);
        var leave = await AskForLeaveAsync(both.Client, Tomorrow, Tomorrow);
        var version = (await ApproveAsync(leave)).GetProperty("leave").GetProperty("version").GetInt32();
        var absence = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.absences WHERE membership_id = $1", both.Member))!;

        Assert.Equal(
            Refused("schedule.own_leave"),
            (await both.Client.DeleteAsync($"workforce/{both.Member}/absences/{absence}")).Refusal);
        Assert.Equal(
            HttpStatusCode.OK, (await both.Client.PostAsync($"leave-requests/{leave.Id}/cancel", new { version })).Status);
        Assert.Equal(0, await CountAsync("org.absences"));
    }

    [Fact]
    public async Task AnotherOrganizationDoesNotReachTheLeave()
    {
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        var foreign = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(foreign);
        var admin = new OrganizationClient(browser, foreign);

        Assert.Equal(NotFound, (await admin.GetAsync($"leave-requests/{leave.Id}/impact")).Refusal);
        Assert.Equal(NotFound, (await DecideAsync(admin, leave, isApproved: true)).Refusal);
        Assert.Empty(ItemsOf(await admin.ReadAsync($"leave-requests?facilityId={foreign.FacilityId}")));
    }

    /// <summary>Whoever plans one site learns that the person is booked in another one, and not for what.</summary>
    [Fact]
    public async Task WorkOfAnotherSiteIsATimeWithoutAContent()
    {
        var other = await Admin.AddFacilityAsync("B2");
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE tenant_id = $1", Organization.Id);
        await Organization.GrantAsync(Member, other, Role.Technician);
        await AddDayShiftAsync(Member);
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
        var manager = await SignInAsync("manager", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1", manager.Member, other);
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        var impact = await manager.Client.ReadAsync($"leave-requests/{leave.Id}/impact");

        Assert.Equal((1, 0), TotalsOf(impact));
        var conflict = Assert.Single(ConflictsOf(impact));
        Assert.Equal(At(Tomorrow, Noon), conflict.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, conflict.GetProperty("work").ValueKind);
        Assert.Empty(DeputiesOf(conflict));
    }

    /// <summary>A deputy does only the types of the own limit, also when both pieces of work have no category.</summary>
    [Fact]
    public async Task ADeputyWithALimitTakesOnlyWorkOfItsTypes()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        await LimitToAsync(second.Member, "corrective");
        var inside = await AddPlacedWorkAsync();
        var outside = await AddPlacedWorkAsync(type: await TypeOfAsync("calibration"));
        await BookAsync(inside, Member, At(Tomorrow, Eight));
        await BookAsync(outside, Member, At(Tomorrow, Noon));
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        var impact = await ReadImpactAsync(leave.Id);

        Assert.Equal((2, 1), TotalsOf(impact));
        Assert.Equal([outside, inside], ConflictsOf(impact).Select(WorkOf));
        Assert.Empty(DeputiesOf(ConflictsOf(impact)[0]));
        Assert.Equal([second.Member], DeputiesOf(ConflictsOf(impact)[1]));
    }

    /// <summary>Booked work outside the limit of the planner takes time. Open work outside it is not mentioned.</summary>
    [Fact]
    public async Task APlannerWithALimitReadsOtherWorkAsATimeWithoutAContent()
    {
        var calibration = await TypeOfAsync("calibration");
        await AddDayShiftAsync(Member);
        await BookAsync(await AddPlacedWorkAsync(type: calibration), Member, At(Tomorrow, Noon));
        await AddPlacedWorkAsync(dueAt: At(Tomorrow, Eight), type: calibration);
        var narrow = await SignInAsync("narrow", Role.Planner);
        await LimitToAsync(narrow.Member, "corrective");
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        Assert.Equal((2, 2), TotalsOf(await ReadImpactAsync(leave.Id)));

        var impact = await narrow.Client.ReadAsync($"leave-requests/{leave.Id}/impact");

        Assert.Equal((1, 0), TotalsOf(impact));
        var conflict = Assert.Single(ConflictsOf(impact));
        Assert.Equal(At(Tomorrow, Noon), conflict.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, conflict.GetProperty("work").ValueKind);
        Assert.Empty(DeputiesOf(conflict));
    }

    [Fact]
    public async Task ARequestSentTwiceIsOneRequest()
    {
        var key = Guid.NewGuid().ToString();
        var body = new { firstDay = Tomorrow, lastDay = Tomorrow };

        var first = await Technician.PostAsync("leave-requests", body, key);
        var second = await Technician.PostAsync("leave-requests", body, key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal(Refused("idempotency.replayed"), second.Refusal);
        Assert.Equal(1, await CountAsync("org.leave_requests"));
    }

    /// <summary>
    /// Nobody but these members can decide any more. An organization always keeps one emergency administrator, so that
    /// member stays active and loses the roles.
    /// </summary>
    private async Task LeaveOnlyAsync(params Guid[] members)
    {
        await Organization.ExecuteAsync(
            "UPDATE identity.memberships SET is_active = false "
            + "WHERE tenant_id = $1 AND id <> ALL ($2) AND NOT is_emergency_admin",
            Organization.Id, members);
        await Organization.ExecuteAsync(
            "DELETE FROM identity.role_assignments r USING identity.memberships m "
            + "WHERE m.id = r.membership_id AND m.tenant_id = $1 AND m.id <> ALL ($2) AND m.is_emergency_admin",
            Organization.Id, members);
    }
}
