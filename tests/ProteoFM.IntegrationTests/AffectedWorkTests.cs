using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What the planner reads after a right, a zone, a qualification, a shift or the leave of a person changed.</summary>
public sealed class AffectedWorkTests(DatabaseFixture database) : PlanningTestBase(database)
{
    [Theory]
    [InlineData("schedule.not_qualified")]
    [InlineData("schedule.no_skill")]
    [InlineData("schedule.no_zone")]
    [InlineData("schedule.outside_shift")]
    [InlineData("schedule.absent")]
    public async Task AChangeLeavesTheWorkWithThePersonAndNamesIt(string reason)
    {
        var second = await SignInAsync("second", Role.Technician);
        var shift = await AddShiftAsync("Day", Eight, Four, Member, second.Member);
        var skill = await AddQualifiedSkillAsync();
        var proof = await QualifyAsync(Member, skill);
        await QualifyAsync(second.Member, skill);
        var work = await AddWorkAsync();
        var booking = await BookAsync(work, Member, At(Tomorrow, Noon));
        Assert.Empty(await ReadAffectedAsync());

        switch (reason)
        {
            case "schedule.not_qualified":
                await RemoveQualificationAsync(Member, proof);
                break;
            case "schedule.no_skill":
                var changed = await Planner.PutAsync(
                    $"workforce/{Member}", new { version = 1, skillIds = Array.Empty<Guid>(), workTypeIds = Array.Empty<Guid>() });
                Assert.Equal(HttpStatusCode.OK, changed.Status);
                break;
            case "schedule.no_zone":
                await AddZoneAsync("Site", null, second.Member);
                break;
            case "schedule.outside_shift":
                var version = (int)(await Organization.ExecuteAsync("SELECT version FROM org.shifts WHERE id = $1", shift))!;
                var saved = await Planner.PutAsync(
                    $"shifts/{shift}/members", new { version, memberIds = new[] { second.Member } });
                Assert.Equal(HttpStatusCode.OK, saved.Status);
                break;
            default:
                await ApproveAsync(await AskForLeaveAsync(Technician, Tomorrow, Tomorrow));
                break;
        }

        // Nothing moved by itself.
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(1, await CountAsync(
            "org.bookings", $"id = '{booking.Id}' AND membership_id = '{Member}' AND released_at IS NULL"));
        Assert.Equal([(work, Member, reason)], await ReadAffectedAsync());

        // The planner chooses the next person, with the version that the list names.
        var row = Assert.Single(
            ItemsOf(await Planner.ReadAsync($"workforce/affected?facilityId={Organization.FacilityId}")));
        Assert.Equal(booking.Id, row.GetProperty("bookingId").GetGuid());
        var moved = await Planner.PostAsync($"bookings/{booking.Id}/move", new
        {
            version = row.GetProperty("bookingVersion").GetInt32(),
            membershipId = second.Member,
            startsAt = At(Tomorrow, Noon),
        });

        Assert.Equal(HttpStatusCode.OK, moved.Status);
        Assert.Equal(second.Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Empty(await ReadAffectedAsync());
    }

    [Fact]
    public async Task WorkOfAPersonWithoutTheRightWaitsForThePlanner()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var work = await AddWorkAsync();
        await BookAsync(work, Member, At(Tomorrow, Noon));

        var saved = await Planner.PutAsync($"members/{Member}/roles", new
        {
            version = 1,
            grants = new[] { new { role = "Requester", facilityId = Organization.FacilityId } },
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);

        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        var row = Assert.Single(
            ItemsOf(await Planner.ReadAsync($"workforce/affected?facilityId={Organization.FacilityId}")));
        Assert.Equal((work, "schedule.no_permission"), (WorkOf(row), TextOf(row, "reason")));
        // The time of the person ended with the right. The work itself did not move.
        Assert.Equal(JsonValueKind.Null, row.GetProperty("bookingId").ValueKind);

        await AssignAsync(work, second.Member);
        Assert.Empty(await ReadAffectedAsync());
    }

    [Fact]
    public async Task WorkWithoutATimeCountsOnTheDayOnWhichItIsDue()
    {
        var inside = await AddPlacedWorkAsync(dueAt: At(Tomorrow, Noon), assignee: Member);
        await AddPlacedWorkAsync(dueAt: At(Tomorrow.AddDays(3), Noon), assignee: Member);

        await ApproveAsync(await AskForLeaveAsync(Technician, Tomorrow, Tomorrow));

        Assert.Equal([(inside, Member, "schedule.absent")], await ReadAffectedAsync());
    }

    [Fact]
    public async Task OnlyAPlannerOfTheSiteReadsTheList()
    {
        var other = await Admin.AddFacilityAsync("B2");
        var manager = await SignInAsync("manager", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1", manager.Member, other);
        var path = $"workforce/affected?facilityId={Organization.FacilityId}";

        Assert.Equal(Forbidden, (await Technician.GetAsync(path)).Refusal);
        Assert.Equal(Forbidden, (await manager.Client.GetAsync(path)).Refusal);
        Assert.Empty(ItemsOf(await manager.Client.ReadAsync($"workforce/affected?facilityId={other}")));
    }

    /// <summary>Two pieces of work without a category differ by their type, so one answer does not count for both.</summary>
    [Fact]
    public async Task ALaterLimitByWorkTypeAffectsOnlyTheWorkOfOtherTypes()
    {
        var calibration = await TypeOfAsync("calibration");
        await AddPlacedWorkAsync(dueAt: At(Tomorrow, Eight), assignee: Member);
        var outside = await AddPlacedWorkAsync(dueAt: At(Tomorrow, Noon), assignee: Member, type: calibration);
        var narrow = await SignInAsync("narrow", Role.Planner);
        Assert.Empty(await ReadAffectedAsync());

        await LimitToAsync(Member, "corrective");
        await LimitToAsync(narrow.Member, "corrective");

        Assert.Equal([(outside, Member, "schedule.no_permission")], await ReadAffectedAsync());
        // A planner with a limit does not hear of work outside it, neither by name nor by number.
        var seen = await narrow.Client.ReadAsync($"workforce/affected?facilityId={Organization.FacilityId}");
        Assert.Empty(ItemsOf(seen));
        Assert.Equal(0, seen.GetProperty("total").GetInt32());
    }
}
