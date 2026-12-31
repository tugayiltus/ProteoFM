using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// A27-T: a proof that is out of date and a leave that does not fit stop the automatic assignment. Runs alone, because the
/// sweep takes the sites of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class OutsidePeopleTests(DatabaseFixture database) : OutsidePeopleTestBase(database)
{
    private const int Day = Four - Eight;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        // Six in the morning, so that the shift of the day lies ahead.
        await GoToAsync(At(Tomorrow));
    }

    [Fact]
    public async Task AProofThatIsOutOfDateStopsTheAutomaticAssignment()
    {
        await AddDayShiftAsync(Member);
        await QualifyAsync(Member, await AddQualifiedSkillAsync());
        var key = await ConnectWithPersonAsync();
        await ApplyAsync(key, ProofOf(Today.AddYears(-1), Today.AddDays(-1)));
        var work = await AddWorkAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        Assert.Null(AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal("schedule.not_qualified", TextOf(Assert.Single(await ReadPoolAsync()), "checkCode"));
        Assert.Equal(Refused("schedule.not_qualified"), (await TryBookAsync(work, Member, At(Today, Eight))).Refusal);
        // Our own proof is still there, as it was.
        Assert.Equal(1, await CountAsync("org.qualifications", "valid_until IS NULL"));
        Assert.Equal("Qualification", TextOf(Assert.Single(await ConflictsAsync()), "conflict"));

        // The renewed proof says the same as ours, so nobody has to decide.
        await ApplyAsync(key, ProofOf(Today.AddYears(-1), null, version: 2));
        Assert.Empty(await ConflictsAsync());
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        await AssignAutomaticallyAsync();
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
    }

    [Fact]
    public async Task ALeaveFromOutsideStopsTheAutomaticAssignment()
    {
        await AddDayShiftAsync(Member);
        var key = await ConnectWithPersonAsync();
        // The assistant plans a week ahead, so the person is away for longer.
        await ApplyAsync(key, PeriodOf(At(Today, 0), At(Today.AddDays(60), 0)));
        var work = await AddWorkAsync();
        await SetModeAsync("Automatic");

        await AssignAutomaticallyAsync();

        Assert.Null(AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(0, await CountAsync("org.bookings"));
        Assert.Equal(Refused("schedule.absent"), (await TryBookAsync(work, Member, At(Today, Eight))).Refusal);

        // The planner knows better. From then on our own plan counts.
        await DecidedAsync(isAccepted: false);
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        await AssignAutomaticallyAsync();
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
    }

    [Fact]
    public async Task APeriodThatDoesNotFitWaitsAndOverwritesNothing()
    {
        await AddDayShiftAsync(Member);
        await AskForLeaveAsync(Technician, Today.AddDays(3), Today.AddDays(3));
        var key = await ConnectWithPersonAsync();

        await ApplyAsync(key, DayOf(Tomorrow));
        await ApplyAsync(key, DayOf(Today.AddDays(3), record: "A-2"));

        Assert.Equal(
            ["LeaveRequest", "Shift"],
            (await ConflictsAsync()).Select(row => TextOf(row, "conflict")).Order(StringComparer.Ordinal));
        Assert.Equal(1, await CountAsync("org.shift_members"));
        Assert.Equal(1, await CountAsync("org.leave_requests", "status = 'Waiting'"));
        Assert.Equal(0, await CountAsync("org.absences"));
        Assert.Equal((0, 0), await LoadAsync(Member, Tomorrow));
        var person = Assert.Single(ItemsOf(await ReadCapacityAsync(Tomorrow)));
        Assert.True(Assert.Single(person.GetProperty("absences").EnumerateArray()).GetProperty("isOutside").GetBoolean());
    }

    [Fact]
    public async Task SomebodyWhoIsThereByTheOutsideSystemStaysAwayInOurPlan()
    {
        await AddDayShiftAsync(Member);
        await ApproveAsync(await AskForLeaveAsync(Technician, Tomorrow, Tomorrow));
        var key = await ConnectWithPersonAsync();

        await ApplyAsync(key, DayOf(Tomorrow, "Available"));

        Assert.Equal("Leave", TextOf(Assert.Single(await ConflictsAsync()), "conflict"));
        await DecidedAsync(isAccepted: true);
        Assert.Equal(1, await CountAsync("org.absences"));
        Assert.Equal((0, 0), await LoadAsync(Member, Tomorrow));
    }

    [Fact]
    public async Task AProofFromOutsideCountsOnlyAfterAPlannerAcceptedIt()
    {
        await AddDayShiftAsync(Member);
        await SetProfileAsync(Member, [await AddQualifiedSkillAsync()]);
        var key = await ConnectWithPersonAsync();
        await ApplyAsync(key, ProofOf(Today.AddYears(-1), null));
        var work = await AddWorkAsync();

        Assert.Equal(Refused("schedule.not_qualified"), (await TryBookAsync(work, Member, At(Tomorrow, Eight))).Refusal);
        await DecidedAsync(isAccepted: true);
        await BookAsync(work, Member, At(Tomorrow, Eight));

        // It is taken back outside. The decision was about the entry before.
        await ApplyAsync(key, ProofOf(Today.AddYears(-1), null, version: 2, isWithdrawn: true));
        Assert.Equal(
            Refused("schedule.not_qualified"),
            (await TryBookAsync(await AddWorkAsync(), Member, At(Tomorrow, Eight + (2 * Length)))).Refusal);
        Assert.Equal(0, await CountAsync("org.qualifications"));
    }

    [Fact]
    public async Task TheSameMessageTwiceAndAnOldOneChangeNothing()
    {
        await AddDayShiftAsync(Member);
        var key = await ConnectWithPersonAsync();
        await ApplyAsync(key, DayOf(Tomorrow, version: 2));
        await DecidedAsync(isAccepted: false);

        var again = await SendAsync(key, DayOf(Tomorrow, version: 2));
        var old = await SendAsync(key, DayOf(Tomorrow, "Withdrawn", version: 1));
        // A newer one that says the same does not ask the planner again.
        await ApplyAsync(key, DayOf(Tomorrow, version: 3));

        Assert.True(again.Body.GetProperty("isRepeated").GetBoolean());
        Assert.Equal("OutOfOrder", TextOf(old.Body, "state"));
        Assert.Empty(await ConflictsAsync());
        Assert.Equal(1, await CountAsync("org.outside_availabilities", "state = 'Away' AND review = 'Ignored'"));
        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow));

        // Other hours are something new.
        await ApplyAsync(key, PeriodOf(At(Tomorrow, Eight), At(Tomorrow, Eight + Length), version: 4));
        Assert.Equal((0, Day - Length), await LoadAsync(Member, Tomorrow));
        await ApplyAsync(key, PeriodOf(At(Tomorrow, Eight), At(Tomorrow, Eight + Length), "Withdrawn", version: 5));
        Assert.Empty(await ConflictsAsync());
        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow));
    }

    [Fact]
    public async Task TwoMessagesAtTheSameTimeLeaveOnePeriod()
    {
        await AddDayShiftAsync(Member);
        var key = await ConnectWithPersonAsync();

        var answers = await Task.WhenAll(
            SendAsync(key, DayOf(Tomorrow)), SendAsync(key, DayOf(Tomorrow)), SendAsync(key, DayOf(Tomorrow, version: 2)));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal(1, await CountAsync("org.outside_availabilities"));
        Assert.Equal(2, await CountAsync("org.inbox_events"));
        Assert.Single(await ConflictsAsync());
    }
}
