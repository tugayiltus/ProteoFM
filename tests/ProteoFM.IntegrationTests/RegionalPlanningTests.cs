using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The assistant with zones and qualifications. Runs alone, because the sweep takes the sites of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class RegionalPlanningTests(DatabaseFixture database) : PlanningTestBase(database)
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        // Six in the morning, so that the shift of the day lies ahead.
        await GoToAsync(At(Tomorrow));
    }

    [Fact]
    public async Task WhoseQualificationEndsBeforeTheWorkIsNotAssignedAutomatically()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        // Before the skill asks for a proof, both can be booked. The first person stays the one with the earlier time.
        await BookAsync(await AddWorkAsync(), second.Member, At(Today, Eight), 180);
        var skill = await AddQualifiedSkillAsync();
        await QualifyAsync(Member, skill, validUntil: Today.AddDays(-1));
        await QualifyAsync(second.Member, skill, validUntil: Today);
        var work = await AddWorkAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        Assert.Equal(second.Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Today));
    }

    [Fact]
    public async Task AQualificationThatEndsBeforeTheNextFreeTimeDoesNotCount()
    {
        await AddDayShiftAsync(Member);
        await BookAsync(await AddWorkAsync(), Member, At(Today, Eight), Four - Eight);
        var skill = await AddQualifiedSkillAsync();
        await QualifyAsync(Member, skill, validUntil: Today);
        var work = await AddWorkAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        // The person is qualified now. The first free time is tomorrow, and then the document has ended.
        Assert.Equal("Open", TextOf(await ReadWorkAsync(work), "status"));
        var row = Assert.Single(await ReadPoolAsync(), row => WorkOf(row) == work);
        Assert.Equal("schedule.not_qualified", TextOf(row, "checkCode"));

        // Taken once: two minutes later it can be the next day.
        var next = Tomorrow;
        await AddQualificationAsync(Member, skill, next);
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        await AssignAutomaticallyAsync();

        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal((Length, Four - Eight - Length), await LoadAsync(Member, next));
    }

    [Fact]
    public async Task TheFreerPersonOfAnotherZoneIsNotChosen()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        await BookAsync(await AddWorkAsync(), Member, At(Today, Eight), 180);
        var east = await AddLocationAsync("EAST");
        await AddZoneAsync("East", east, Member);
        var work = await AddPlacedWorkAsync(east);
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal((0, Four - Eight), await LoadAsync(second.Member, Today));
    }

    [Fact]
    public async Task WorkInAZoneWithoutPeopleStaysAndSaysWhy()
    {
        await AddDayShiftAsync(Member);
        var east = await AddLocationAsync("EAST");
        await AddZoneAsync("East", east);
        var work = await AddPlacedWorkAsync(east);
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        var row = Assert.Single(await ReadPoolAsync());
        Assert.Equal((work, "schedule.no_zone"), (WorkOf(row), TextOf(row, "checkCode")));
        Assert.Equal(0, await CountAsync("org.bookings"));
    }

    [Fact]
    public async Task WorkOfAPersonWhoLostTheQualificationIsNotHandedOver()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var skill = await AddQualifiedSkillAsync();
        var proof = await QualifyAsync(Member, skill);
        await QualifyAsync(second.Member, skill);
        var work = await AddWorkAsync();
        await BookAsync(work, Member, At(Today, Noon));
        await SetModeAsync("Automatic");

        await RemoveQualificationAsync(Member, proof);
        await AssignAutomaticallyAsync();
        await DeliverAsync();

        // Somebody else could do it. It is still not the assistant who decides that.
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal((Length, Four - Eight - Length), await LoadAsync(Member, Today));
        Assert.Equal([(work, Member, "schedule.not_qualified")], await ReadAffectedAsync());
    }
}
