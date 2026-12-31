using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class CapacityTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    [Theory]
    [InlineData("postpone")]
    [InlineData("cancel")]
    public async Task PostponedAndCancelledWorkGivesItsTimeBack(string action)
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        await BookAsync(work, Member, At(Tomorrow, Noon));
        Assert.Equal((Length, Four - Eight - Length), await LoadAsync(Member, Tomorrow));

        await ActAsync(Planner, work, action, version => action == "cancel"
            ? new { version, reason = "Not needed." }
            : new { version, until = At(Tomorrow.AddDays(3)) });

        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
        // The time is free for other work at once.
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
    }

    [Fact]
    public async Task WorkThatGoesToAnotherPersonByHandGivesItsTimeBack()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var work = await AddWorkAsync();
        await BookAsync(work, Member, At(Tomorrow, Noon));

        await AssignAsync(work, second.Member);

        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
        Assert.Equal((0, Four - Eight), await LoadAsync(second.Member, Tomorrow));
        Assert.Equal(work, WorkOf(Assert.Single(await ReadPoolAsync("&kind=Unscheduled"))));
    }

    [Fact]
    public async Task ANightShiftIsOneShift()
    {
        const int Ten = 1320;
        const int Six = 360;
        await AddShiftAsync("Night", Ten, Six, Member);
        // From 23:00 to 02:00 of the next day.
        await BookAsync(await AddWorkAsync(minutes: 180), Member, At(Tomorrow, 1380));

        var night = Assert.Single(await ShiftsOfAsync(Member, Tomorrow));

        Assert.Equal(At(Tomorrow, Ten), night.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(At(Tomorrow.AddDays(1), Six), night.GetProperty("endsAt").GetDateTimeOffset());
        Assert.Equal(480, night.GetProperty("minutes").GetInt32());
        Assert.Equal((180, 300), LoadOf(night));
        // The booking belongs to the night that began on the day before, and takes nothing from the next one.
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow.AddDays(1), 120));
        Assert.Equal((240, 240), await LoadAsync(Member, Tomorrow));
        Assert.Equal((0, 480), await LoadAsync(Member, Tomorrow.AddDays(1)));
    }

    [Fact]
    public async Task AnAbsenceTakesTimeFromTheShift()
    {
        await AddDayShiftAsync(Member);
        var added = await Planner.PostAsync(
            $"workforce/{Member}/absences", new { startsAt = At(Tomorrow, Noon), endsAt = At(Tomorrow, Four + 60) });
        var absence = Assert.Single(added.Body.GetProperty("absences").EnumerateArray()).GetProperty("id").GetGuid();

        Assert.Equal((0, Noon - Eight), await LoadAsync(Member, Tomorrow));

        Assert.Equal(HttpStatusCode.OK, (await Planner.DeleteAsync($"workforce/{Member}/absences/{absence}")).Status);
        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
    }

    [Fact]
    public async Task AnAbsenceCoversWholeMinutes()
    {
        await AddDayShiftAsync(Member);

        var added = await Planner.PostAsync($"workforce/{Member}/absences", new
        {
            startsAt = At(Tomorrow, Noon).AddSeconds(30),
            endsAt = At(Tomorrow, Noon + 10).AddSeconds(1),
        });

        var absence = Assert.Single(added.Body.GetProperty("absences").EnumerateArray());
        Assert.Equal(At(Tomorrow, Noon), absence.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(At(Tomorrow, Noon + 11), absence.GetProperty("endsAt").GetDateTimeOffset());
        Assert.Equal((0, Four - Eight - 11), await LoadAsync(Member, Tomorrow));
    }

    [Fact]
    public async Task TheFiltersNameTheTeamTheDepartmentAndThePerson()
    {
        var second = await SignInAsync("second", Role.Technician);
        var team = await CreateTeamAsync(Member);
        var department = await Planner.PostAsync("departments", new { code = "OPS", name = "Operations" });
        await Organization.ExecuteAsync(
            "INSERT INTO org.department_members (tenant_id, department_id, membership_id) VALUES ($1, $2, $3)",
            Organization.Id, department.Id, second.Member);

        Assert.Equal(2, (await ReadCapacityAsync(Tomorrow)).GetProperty("total").GetInt32());
        Assert.Equal([Member], await PeopleAsync($"&teamId={team}"));
        Assert.Equal([second.Member], await PeopleAsync($"&departmentId={department.Id}"));
        Assert.Equal([second.Member], await PeopleAsync("&search=second"));

        async Task<IEnumerable<Guid>> PeopleAsync(string filter) =>
            ItemsOf(await ReadCapacityAsync(Tomorrow, filter: filter)).Select(row => row.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ThePoolHoldsTheWorkWithoutAPerson()
    {
        await AddSkillAsync("Welder");
        var team = await CreateTeamAsync(Member);
        var (open, queued, given) = (
            await AddWorkAsync(), await AddWorkAsync(team), await AddWorkAsync(assignee: Member));

        var pool = await ReadPoolAsync();

        Assert.Equal([open, queued], pool.Select(WorkOf));
        Assert.All(pool, row => Assert.Equal("Welder", row.GetProperty("skills")[0].GetString()));
        Assert.All(pool, row => Assert.Equal(Length, row.GetProperty("estimateMinutes").GetInt32()));
        Assert.Equal([queued], (await ReadPoolAsync($"&teamId={team}")).Select(WorkOf));
        Assert.Equal([given], (await ReadPoolAsync("&kind=Unscheduled")).Select(WorkOf));
    }

    /// <summary>
    /// Whoever cannot do the work any more stands on no board, so the time goes back and the work into the pool. A
    /// booking that has ended stays as it was.
    /// </summary>
    [Theory]
    [InlineData("roles")]
    [InlineData("deactivate")]
    [InlineData("leave")]
    public async Task WorkOfAPersonWhoIsNoLongerATechnicianGoesBackToThePool(string way)
    {
        var person = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(person.Member);
        var (over, open) = (await AddWorkAsync(), await AddWorkAsync());
        var past = await BookAsync(over, person.Member, At(Tomorrow, Noon));
        var next = await BookAsync(open, person.Member, At(Tomorrow.AddDays(1), Noon));
        await GoToAsync(At(Tomorrow, Four));

        await EndTechnicianAsync(way, person.Member, person.Email);

        var waiting = Assert.Single(await ReadPoolAsync("&kind=Unscheduled"));
        Assert.Equal(open, WorkOf(waiting));
        Assert.Equal(person.Member, waiting.GetProperty("assigneeId").GetGuid());
        Assert.Equal(1, await CountAsync("org.bookings", $"id = '{past.Id}' AND released_at IS NULL"));
        Assert.Equal(1, await CountAsync(
            "org.bookings", $"id = '{next.Id}' AND released_at IS NOT NULL AND version = {next.Version + 1}"));
    }

    [Fact]
    public async Task ARoleThatEndsInOneSiteLeavesTheTimeInTheOther()
    {
        var other = await Admin.AddFacilityAsync("B2");
        await Organization.GrantAsync(Member, other, Role.Technician);
        await AddDayShiftAsync(Member);
        await AddShiftAsync(other, "Late", Four, Four + 240, Member);
        var here = await AddWorkAsync();
        var there = await AddWorkAsync(facility: other);
        var ends = await BookAsync(here, Member, At(Tomorrow, Noon));
        var stays = await BookAsync(there, Member, At(Tomorrow, Four));

        await SetRolesAsync(Member, "Technician", other);

        Assert.Equal(1, await CountAsync("org.bookings", $"id = '{ends.Id}' AND released_at IS NOT NULL"));
        Assert.Equal(1, await CountAsync("org.bookings", $"id = '{stays.Id}' AND released_at IS NULL"));
        Assert.Equal([here], (await ReadPoolAsync("&kind=Unscheduled")).Select(WorkOf));
    }

    /// <summary>A person of two sites is busy in both. A planner of one site does not learn what the other work is.</summary>
    [Fact]
    public async Task WorkOfAnotherSiteShowsOnlyThatThePersonIsBusy()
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

        var capacity = await manager.Client.ReadAsync(
            $"work-schedule/capacity?facilityId={other}&from={Text(Tomorrow)}&days=1");

        var booking = Assert.Single(Assert.Single(ItemsOf(capacity)).GetProperty("bookings").EnumerateArray());
        Assert.Equal(At(Tomorrow, Noon), booking.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("work").ValueKind);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await manager.Client.GetAsync(
                $"work-schedule/capacity?facilityId={Organization.FacilityId}&from={Text(Tomorrow)}&days=1")).Refusal);
    }

    /// <summary>The plan says when somebody should work, the timer says when they did.</summary>
    [Fact]
    public async Task TheWorkedTimeStandsBesideThePlannedOne()
    {
        const int Worked = 5;
        // Taken once: five minutes later it can be the next day.
        var planned = At(Tomorrow, Noon);
        await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        await BookAsync(work, Member, planned);
        var startedAt = Api.Clock.GetUtcNow();
        await ActAsync(Technician, work, "start");
        Api.Clock.Advance(TimeSpan.FromMinutes(Worked));
        await ActAsync(
            Technician, work, "hold", version => new { version, reason = "Parts", note = "Seal is missing." });

        var capacity = await ReadCapacityAsync(DateOnly.FromDateTime(startedAt.UtcDateTime), 2, $"&memberId={Member}");

        var person = Assert.Single(ItemsOf(capacity));
        Assert.Equal(1, capacity.GetProperty("total").GetInt32());
        Assert.Equal(planned, Assert.Single(person.GetProperty("bookings").EnumerateArray())
            .GetProperty("startsAt").GetDateTimeOffset());
        var worked = Assert.Single(person.GetProperty("worked").EnumerateArray());
        Assert.Equal(work, WorkOf(worked));
        Assert.Equal(
            TimeSpan.FromMinutes(Worked),
            worked.GetProperty("endedAt").GetDateTimeOffset() - worked.GetProperty("startedAt").GetDateTimeOffset());

        // Whoever may not see the work learns only that the person was busy.
        var limited = await SignInAsync("limited", Role.Planner);
        var other = (string)(await Organization.ExecuteAsync(
            "SELECT key FROM org.work_types WHERE tenant_id = $1 AND id <> $2 ORDER BY key LIMIT 1", Organization.Id,
            WorkType))!;
        await LimitToAsync(limited.Member, other);
        var seen = await limited.Client.ReadAsync(
            $"work-schedule/capacity?facilityId={Organization.FacilityId}&memberId={Member}"
            + $"&from={Text(DateOnly.FromDateTime(startedAt.UtcDateTime))}&days=2");
        var hidden = Assert.Single(Assert.Single(ItemsOf(seen)).GetProperty("worked").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("work").ValueKind);
    }

    private async Task EndTechnicianAsync(string way, Guid member, string email)
    {
        switch (way)
        {
            case "roles":
                await SetRolesAsync(member, "Requester", Organization.FacilityId);
                break;
            case "deactivate":
                var closed = await Planner.PostAsync($"members/{member}/deactivate", new { version = 1 });
                Assert.Equal(HttpStatusCode.OK, closed.Status);
                break;
            default:
                using (var browser = await Api.SignInAsync(Organization, email))
                using (var left = await browser.PostAsync(
                    "/api/v1/profile/leave", new Credentials(TestOrganization.Password, null, null)))
                {
                    Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
                }

                break;
        }
    }

    private async Task SetRolesAsync(Guid member, string role, Guid facility)
    {
        var saved = await Planner.PutAsync(
            $"members/{member}/roles", new { version = 1, grants = new[] { new { role, facilityId = facility } } });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
    }
}
