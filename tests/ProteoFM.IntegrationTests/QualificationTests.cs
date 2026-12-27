using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The validity of a qualification against the time of the work.</summary>
public sealed class QualificationTests(DatabaseFixture database) : PlanningTestBase(database)
{
    private const int Ten = 1320;
    private const int Six = 360;

    [Fact]
    public async Task TheQualificationHasToBeValidForTheWholeBooking()
    {
        await AddShiftAsync("Night", Ten, Six, Member);
        var skill = await AddQualifiedSkillAsync();
        await QualifyAsync(Member, skill, validUntil: Tomorrow);
        var work = await AddWorkAsync();

        // The work starts on the last valid day and ends half an hour after it.
        Assert.Equal(
            Refused("schedule.not_qualified"),
            (await TryBookAsync(work, Member, At(Tomorrow, 24 * 60).AddMinutes(-Length / 2))).Refusal);

        // Two documents without a gap are as good as one.
        await AddQualificationAsync(Member, skill, Tomorrow.AddDays(1), Tomorrow.AddDays(1));
        await BookAsync(work, Member, At(Tomorrow, 24 * 60).AddMinutes(-Length / 2));
    }

    [Fact]
    public async Task ASkillWithoutAQualificationCountsOnlyWhereNoneIsNeeded()
    {
        await AddDayShiftAsync(Member);
        var skill = await AddSkillAsync();
        await SetProfileAsync(Member, [skill]);
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Eight));
        var work = await AddWorkAsync();

        var changed = await Planner.PutAsync($"skills/{skill}", new
        {
            version = 1,
            name = "Electrician",
            workTypeIds = new[] { WorkType },
            isActive = true,
            needsQualification = true,
        });
        Assert.Equal(HttpStatusCode.OK, changed.Status);

        Assert.Equal(
            Refused("schedule.not_qualified"), (await TryBookAsync(work, Member, At(Tomorrow, Noon))).Refusal);
        await AddQualificationAsync(Member, skill, Tomorrow);
        await BookAsync(work, Member, At(Tomorrow, Noon));
    }

    [Fact]
    public async Task APersonWhoIsBusyAtTheSameTimeGetsNoSecondBooking()
    {
        await AddDayShiftAsync(Member);
        var skill = await AddQualifiedSkillAsync();
        await QualifyAsync(Member, skill);
        await AddZoneAsync("Site", null, Member);
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
        var second = await AddWorkAsync();

        Assert.Equal(
            Refused("schedule.overlap"), (await TryBookAsync(second, Member, At(Tomorrow, Noon + 30))).Refusal);
        Assert.Equal("Open", TextOf(await ReadWorkAsync(second), "status"));
        Assert.Equal((Length, Four - Eight - Length), await LoadAsync(Member, Tomorrow));
    }

    [Fact]
    public async Task WrongDaysAndPeopleAreRefused()
    {
        var skill = await AddQualifiedSkillAsync();
        var reader = await SignInAsync("reader", Role.Requester);
        var id = await QualifyAsync(Member, skill);
        var path = $"workforce/{Member}/qualifications";

        Assert.Equal(["validUntil"], (await Planner.PostAsync(
            path, new { skillId = skill, validFrom = Tomorrow, validUntil = Today })).Fields);
        Assert.Equal(["validFrom"], (await Planner.PostAsync(
            path, new { skillId = skill, validFrom = Today.AddYears(-60) })).Fields);
        Assert.Equal(["skillId"], (await Planner.PostAsync(
            path, new { skillId = Guid.NewGuid(), validFrom = Today })).Fields);
        Assert.Equal(NotFound, (await Planner.PostAsync(
            $"workforce/{reader.Member}/qualifications", new { skillId = skill, validFrom = Today })).Refusal);
        Assert.Equal(NotFound, (await Planner.DeleteAsync($"{path}/{Guid.NewGuid()}")).Refusal);
        Assert.Equal(Forbidden, (await Technician.PostAsync(path, new { skillId = skill, validFrom = Today })).Refusal);
        Assert.Equal(id, Assert.Single((await Planner.ReadAsync(path)).EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ATechnicianReadsOnlyTheOwnQualifications()
    {
        const string Path = "workforce/mine/qualifications";
        var skill = await AddQualifiedSkillAsync();
        var id = await QualifyAsync(Member, skill);
        var other = await SignInAsync("second", Role.Technician);

        Assert.Equal(id, Assert.Single((await Technician.ReadAsync(Path)).EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty((await other.Client.ReadAsync(Path)).EnumerateArray());
        Assert.Equal(Forbidden, (await other.Client.GetAsync($"workforce/{Member}/qualifications")).Refusal);
    }
}
