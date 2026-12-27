using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the notifications go out for every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ShiftHandoverTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    private const int NightStart = 1320;
    private const int NightEnd = 360;
    private const string Reason = "The day is full.";

    [Fact]
    public async Task TheRecordAndItsTimesStay()
    {
        var (night, booking, work) = await PrepareAsync();
        var before = await ReadWorkAsync(work);
        var booked = (await Planner.ReadAsync($"bookings/{booking.Id}")).GetProperty("startsAt").GetDateTimeOffset();
        await DeliverAsync();
        Assert.Equal(0, await NotesOfAsync(night.Member));

        var handed = await HandOverAsync(booking, night.Member, note: "The valve is closed.");

        Assert.True(handed.Status == HttpStatusCode.OK, $"{handed.Status} {handed.Body}");
        Assert.NotEqual(booking.Id, handed.Id);
        var after = await ReadWorkAsync(work);
        Assert.Equal(TextOf(before, "number"), TextOf(after, "number"));
        Assert.Equal(TextOf(before, "status"), TextOf(after, "status"));
        Assert.Equal(before.GetProperty("createdAt").GetDateTimeOffset(), after.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(night.Member, AssigneeOf(after));
        var former = await Planner.ReadAsync($"bookings/{booking.Id}");
        Assert.True(former.GetProperty("isReleased").GetBoolean());
        Assert.Equal(booked, former.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(Member, former.GetProperty("membershipId").GetGuid());

        var record = Assert.Single((await Planner.ReadAsync($"work-orders/{work}/handovers")).EnumerateArray());
        Assert.Equal(Reason, TextOf(record, "reason"));
        Assert.Equal("The valve is closed.", TextOf(record, "note"));
        Assert.Equal(EmailOf("tech"), TextOf(record, "fromName"));
        Assert.Equal(night.Email, TextOf(record, "toName"));
        Assert.Equal(booked, record.GetProperty("fromStartsAt").GetDateTimeOffset());
        Assert.Equal(At(Tomorrow, NightStart), record.GetProperty("toStartsAt").GetDateTimeOffset());
        await DeliverAsync();
        Assert.Equal(1, await NotesOfAsync(night.Member));
    }

    [Fact]
    public async Task TheLoadOfBothShiftsChanges()
    {
        var (night, booking, work) = await PrepareAsync();
        var preview = (await Planner.PostAsync(
            "bookings/preview",
            new { workOrderId = work, membershipId = night.Member, startsAt = At(Tomorrow, NightStart) })).Body;

        await HandOverAsync(booking, night.Member);

        const int Day = Four - Eight;
        const int Night = 480;
        Assert.Equal((Length, Day - Length), LoadOf(preview.GetProperty("source")));
        Assert.Equal((0, Day), LoadOf(preview.GetProperty("sourceAfter")));
        Assert.Equal((0, Night), LoadOf(preview.GetProperty("target")));
        Assert.Equal((Length, Night - Length), LoadOf(preview.GetProperty("targetAfter")));
        Assert.Equal((0, Day), await LoadAsync(Member, Tomorrow));
        Assert.Equal((Length, Night - Length), await LoadAsync(night.Member, Tomorrow));
    }

    [Fact]
    public async Task ATeamThatDoesNotFitIsRefused()
    {
        var (night, booking, work) = await PrepareAsync();
        var without = await CreateTeamAsync(Member);
        var fitting = await CreateTeamAsync(night.Member);

        Assert.Equal(Refused("schedule.wrong_team"), (await HandOverAsync(booking, night.Member, without)).Refusal);
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(0, await CountAsync("org.shift_handovers"));

        Assert.Equal(HttpStatusCode.OK, (await HandOverAsync(booking, night.Member, fitting)).Status);
        Assert.Equal(fitting, (await ReadWorkAsync(work)).GetProperty("team").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task APersonWithoutTheSkillDoesNotTakeOver()
    {
        var (night, booking, work) = await PrepareAsync();
        await AddSkillAsync();

        Assert.Equal(Refused("schedule.no_skill"), (await HandOverAsync(booking, night.Member)).Refusal);
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
    }

    [Fact]
    public async Task AHandoverNeedsAReasonAndAnotherShift()
    {
        var (_, booking, _) = await PrepareAsync();

        var silent = await HandOverAsync(booking, Member, reason: " ");
        Assert.Equal(HttpStatusCode.BadRequest, silent.Status);
        Assert.Equal(["reason"], silent.Fields);
        var same = await Planner.PostAsync($"bookings/{booking.Id}/handover", new
        {
            version = booking.Version,
            membershipId = Member,
            startsAt = At(Tomorrow, Eight),
            reason = Reason,
        });
        Assert.Equal(Refused("schedule.same_shift"), same.Refusal);
    }

    [Fact]
    public async Task ARepeatWithTheSameKeyHandsOverOnce()
    {
        var (night, booking, _) = await PrepareAsync();

        await HandOverAsync(booking, night.Member, key: "hand-once");
        await HandOverAsync(booking, night.Member, key: "hand-once");
        await DeliverAsync();

        Assert.Equal(1, await CountAsync("org.shift_handovers"));
        Assert.Equal(1, await CountAsync("org.bookings", "released_at IS NULL"));
        Assert.Equal(1, await NotesOfAsync(night.Member));
    }

    /// <summary>The clearing gives such a booking back. If one is left all the same, no words get in through it.</summary>
    [Fact]
    public async Task AHandoverKeepsNoWordsAboutAPersonWhoWasCleared()
    {
        var (night, booking, _) = await PrepareAsync();
        await Organization.ExecuteAsync(
            "UPDATE identity.memberships SET is_active = false, personal_data_cleared_at = now() WHERE id = $1", Member);

        var handed = await HandOverAsync(booking, night.Member, reason: "Went home ill.", note: "Felt dizzy.");

        Assert.True(handed.Status == HttpStatusCode.OK, $"{handed.Status} {handed.Body}");
        Assert.Equal(1, await CountAsync("org.shift_handovers", "reason LIKE '#%' AND note IS NULL"));
    }

    /// <summary>Work of the technician at noon, and a person of the night shift who is free.</summary>
    private async Task<(Person Night, Answer Booking, Guid Work)> PrepareAsync()
    {
        var night = await SignInAsync("night", Role.Technician);
        await AddDayShiftAsync(Member);
        await AddShiftAsync("Night", NightStart, NightEnd, night.Member);
        var work = await AddWorkAsync();
        return (night, await BookAsync(work, Member, At(Tomorrow, Noon)), work);
    }

    private Task<Answer> HandOverAsync(
        Answer booking, Guid member, Guid? team = null, string reason = Reason, string? note = null, string? key = null) =>
        Planner.PostAsync($"bookings/{booking.Id}/handover", new
        {
            version = booking.Version,
            membershipId = member,
            startsAt = At(Tomorrow, NightStart),
            teamId = team,
            reason,
            note,
        }, key);
}
