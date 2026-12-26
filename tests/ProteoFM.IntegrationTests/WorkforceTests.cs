using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class WorkforceTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string) OldVersion = (HttpStatusCode.Conflict, "version.conflict");
    private static readonly int[] Monday = [1];

    [Fact]
    public async Task AShiftKeepsItsTermsAndItsPeople()
    {
        var id = await AddDayShiftAsync(Member);
        var shift = Assert.Single((await Planner.ReadAsync("shifts")).EnumerateArray());
        Assert.Equal(Member, Assert.Single(shift.GetProperty("members").EnumerateArray()).GetProperty("id").GetGuid());
        var version = shift.GetProperty("version").GetInt32();
        var change = new
        {
            version,
            facilityId = Organization.FacilityId,
            name = "Early",
            startMinute = Morning,
            endMinute = Noon,
            weekdays = Monday,
            isActive = true,
        };

        var saved = await Planner.PutAsync($"shifts/{id}", change);

        Assert.True(saved.Status == HttpStatusCode.OK, $"{saved.Status} {saved.Body}");
        Assert.Equal(OldVersion, (await Planner.PutAsync($"shifts/{id}", change)).Refusal);
        shift = Assert.Single((await Planner.ReadAsync("shifts")).EnumerateArray());
        Assert.Equal("Early", TextOf(shift, "name"));
        Assert.Equal([1], shift.GetProperty("weekdays").EnumerateArray().Select(day => day.GetInt32()));
    }

    [Fact]
    public async Task ANameExistsOnce()
    {
        await AddDayShiftAsync();
        await AddSkillAsync();

        var shift = await Planner.PostAsync("shifts", new
        {
            facilityId = Organization.FacilityId,
            name = "day",
            startMinute = Eight,
            endMinute = Four,
            weekdays = Monday,
        });
        var skill = await Planner.PostAsync("skills", new { name = "electrician", workTypeIds = Array.Empty<Guid>() });

        Assert.Equal(Refused("schedule.shift_name_taken"), shift.Refusal);
        Assert.Equal(Refused("schedule.skill_name_taken"), skill.Refusal);
    }

    [Fact]
    public async Task AProfileKnowsItsVersion()
    {
        var skill = await AddSkillAsync();
        await SetProfileAsync(Member, [skill], WorkType);

        var person = ItemsOf(await Planner.ReadAsync($"workforce?facilityId={Organization.FacilityId}"))
            .Single(row => row.GetProperty("id").GetGuid() == Member);
        Assert.Equal(skill, Assert.Single(person.GetProperty("skillIds").EnumerateArray()).GetGuid());
        Assert.Equal(WorkType, Assert.Single(person.GetProperty("workTypeIds").EnumerateArray()).GetGuid());
        var late = await Planner.PutAsync(
            $"workforce/{Member}", new { version = 0, skillIds = Array.Empty<Guid>(), workTypeIds = Array.Empty<Guid>() });
        Assert.Equal(OldVersion, late.Refusal);
    }

    [Fact]
    public async Task ATechnicianDoesNotSeeOrChangeThePeople()
    {
        Assert.Equal(Forbidden, (await Technician.GetAsync($"workforce?facilityId={Organization.FacilityId}")).Refusal);
        Assert.Equal(Forbidden, (await Technician.GetAsync(
            $"work-schedule/capacity?facilityId={Organization.FacilityId}&from={Text(Today)}&days=1")).Refusal);
        Assert.Equal(Forbidden, (await Technician.PostAsync(
            "skills", new { name = "Welder", workTypeIds = Array.Empty<Guid>() })).Refusal);
        Assert.Equal(Forbidden, (await Technician.PostAsync(
            $"workforce/{Member}/absences",
            new { startsAt = At(Tomorrow, Noon), endsAt = At(Tomorrow, Noon + Length) })).Refusal);
    }
}
