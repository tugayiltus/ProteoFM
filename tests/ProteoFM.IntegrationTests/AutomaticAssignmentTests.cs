using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the sites of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class AutomaticAssignmentTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        // Six in the morning, so that the shift of the day lies ahead.
        await GoToAsync(At(Tomorrow));
    }

    [Fact]
    public async Task TheFreerPersonWithoutTheSkillIsNotChosen()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        await BookAsync(await AddWorkAsync(), Member, At(Today, Eight), 180);
        await SetProfileAsync(Member, [await AddSkillAsync()]);
        var work = await AddWorkAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();
        await DeliverAsync();

        var present = await ReadWorkAsync(work);
        Assert.Equal("Assigned", TextOf(present, "status"));
        Assert.Equal(Member, AssigneeOf(present));
        Assert.Equal((180 + Length, Four - Eight - 180 - Length), await LoadAsync(Member, Today));
        Assert.Equal((0, Four - Eight), await LoadAsync(second.Member, Today));
        Assert.Equal(2, await NotesOfAsync(Member));
        // The assignment, the booking and the reason in the history belong to one transaction.
        Assert.Equal(1, await CountAsync("org.bookings", $"work_order_id = '{work}' AND is_automatic"));
        Assert.Equal(1, await CountAsync(
            "platform.audit_events", $"action = 'work_order.assigned_automatically' AND subject_id = '{work}'"));
    }

    [Fact]
    public async Task OfTwoPeopleTheOneWithTheEarlierTimeIsChosen()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        await BookAsync(await AddWorkAsync(), Member, At(Today, Eight));
        var work = await AddWorkAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        Assert.Equal(second.Member, AssigneeOf(await ReadWorkAsync(work)));
    }

    [Fact]
    public async Task WithoutACandidateTheWorkStaysAndSaysWhy()
    {
        await AddDayShiftAsync(Member);
        var skill = await AddSkillAsync();
        var work = await AddWorkAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        Assert.Equal("Open", TextOf(await ReadWorkAsync(work), "status"));
        var row = Assert.Single(await ReadPoolAsync());
        Assert.Equal((work, "schedule.no_skill"), (WorkOf(row), TextOf(row, "checkCode")));
        Assert.Equal(0, await CountAsync("org.bookings"));

        // As soon as somebody learns the skill, the next run gives the work out and the warning goes.
        await SetProfileAsync(Member, [skill]);
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        await AssignAutomaticallyAsync();
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(0, await CountAsync("org.assignment_checks"));
    }

    [Fact]
    public async Task WhatAPersonDecidedStays()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var given = await AddWorkAsync(assignee: second.Member);
        var takenAway = await AddWorkAsync(assignee: Member);
        await AssignAsync(takenAway, null);
        var version = await WorkVersionAsync(given);
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        var present = await ReadWorkAsync(given);
        Assert.Equal((second.Member, version), (AssigneeOf(present), present.GetProperty("version").GetInt32()));
        Assert.Null(AssigneeOf(await ReadWorkAsync(takenAway)));
        Assert.Equal("schedule.left_by_hand", TextOf(Assert.Single(await ReadPoolAsync()), "checkCode"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Off")]
    [InlineData("Proposal")]
    public async Task OnlyTheAutomaticModeGivesOutWork(string? mode)
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        if (mode is not null)
        {
            await SetModeAsync("Automatic");
            await SetModeAsync(mode);
        }

        await AssignAutomaticallyAsync();

        Assert.Null(AssigneeOf(await ReadWorkAsync(work)));
    }

    /// <summary>Two workers at the same moment give a person no time twice and work no person twice.</summary>
    [Fact]
    public async Task TwoWorkersDoNotGiveOutTwice()
    {
        await AddDayShiftAsync(Member);
        await AddWorkAsync();
        await AddWorkAsync();
        await SetModeAsync("Automatic");

        await Task.WhenAll(AssignAutomaticallyAsync(), AssignAutomaticallyAsync());

        Assert.Equal(2, await CountAsync("org.bookings"));
        Assert.Equal(2, await CountAsync("platform.audit_events", "action = 'work_order.assigned_automatically'"));
        Assert.Equal((2 * Length, Four - Eight - (2 * Length)), await LoadAsync(Member, Today));
    }
}
