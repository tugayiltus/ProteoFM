using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the notifications go out for every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class DispatchTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    [Fact]
    public async Task AProposalChangesNothing()
    {
        await GoToAsync(At(Tomorrow));
        await AddDayShiftAsync(Member);
        await SetModeAsync("Proposal");
        var works = new[] { await AddWorkAsync(), await AddWorkAsync() };
        var versions = new[] { await WorkVersionAsync(works[0]), await WorkVersionAsync(works[1]) };

        var plan = await PreviewAsync(works);
        await AssignAutomaticallyAsync();

        var rows = ItemsOf(plan);
        Assert.All(rows, row => Assert.Equal(Member, row.GetProperty("person").GetProperty("id").GetGuid()));
        // The second piece of work gets the time after the first one.
        Assert.Equal(
            rows[0].GetProperty("startsAt").GetDateTimeOffset().AddMinutes(Length),
            rows[1].GetProperty("startsAt").GetDateTimeOffset());
        Assert.All(rows, row => Assert.Equal(
            LoadOf(row.GetProperty("before")).Booked + Length, LoadOf(row.GetProperty("after")).Booked));
        Assert.Equal(0, await CountAsync("org.bookings"));
        Assert.Equal(0, await CountAsync("org.assignment_checks"));
        for (var index = 0; index < works.Length; index++)
        {
            var work = await ReadWorkAsync(works[index]);
            Assert.Null(AssigneeOf(work));
            Assert.Equal(("Open", versions[index]), (TextOf(work, "status"), work.GetProperty("version").GetInt32()));
        }
    }

    [Fact]
    public async Task OneConflictDoesNotStopTheOthers()
    {
        await GoToAsync(At(Tomorrow));
        await AddDayShiftAsync(Member);
        await SetModeAsync("Proposal");
        var works = new[] { await AddWorkAsync(), await AddWorkAsync(), await AddWorkAsync() };
        var plan = await PreviewAsync(works);
        // Meanwhile somebody books the time that the second row wants.
        var wanted = ItemsOf(plan)[1].GetProperty("startsAt").GetDateTimeOffset();
        await BookAsync(await AddWorkAsync(), Member, wanted);

        var results = (await DispatchAsync(plan)).Body.EnumerateArray().ToList();

        Assert.Equal(
            [null, "schedule.overlap", null],
            results.Select(row => row.GetProperty("code").GetString()));
        Assert.Equal("Assigned", TextOf(await ReadWorkAsync(works[0]), "status"));
        Assert.Equal("Assigned", TextOf(await ReadWorkAsync(works[2]), "status"));
        var left = await ReadWorkAsync(works[1]);
        Assert.Equal("Open", TextOf(left, "status"));
        Assert.Null(AssigneeOf(left));
        Assert.Equal(works[1], WorkOf(Assert.Single(await ReadPoolAsync())));
    }

    [Fact]
    public async Task ARepeatChangesNothingTwice()
    {
        await GoToAsync(At(Tomorrow));
        await AddDayShiftAsync(Member);
        await SetModeAsync("Proposal");
        var plan = await PreviewAsync(await AddWorkAsync(), await AddWorkAsync());

        var first = await DispatchAsync(plan, "dispatch-once");
        var again = await DispatchAsync(plan, "dispatch-once");
        await DeliverAsync();

        Assert.All(first.Body.EnumerateArray(), row => Assert.Null(row.GetProperty("code").GetString()));
        Assert.All(again.Body.EnumerateArray(), row => Assert.Null(row.GetProperty("code").GetString()));
        Assert.Equal(2, await CountAsync("org.bookings"));
        Assert.Equal(2, await NotesOfAsync(Member));
        // Without the key the work is not waiting any more, so nothing happens either.
        Assert.All(
            (await DispatchAsync(plan)).Body.EnumerateArray(),
            row => Assert.NotNull(row.GetProperty("code").GetString()));
        Assert.Equal(2, await CountAsync("org.bookings"));
    }

    [Fact]
    public async Task AnotherPolicyStopsTheRows()
    {
        await GoToAsync(At(Tomorrow));
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        Assert.Equal(
            Refused("schedule.assignment_off"),
            (await Planner.PostAsync(
                "dispatch/preview", new { facilityId = Organization.FacilityId, workOrderIds = new[] { work } })).Refusal);
        await SetModeAsync("Proposal");
        var plan = await PreviewAsync(work);
        await SetModeAsync("Automatic");

        var row = Assert.Single((await DispatchAsync(plan)).Body.EnumerateArray());

        Assert.Equal("schedule.policy_changed", TextOf(row, "code"));
        Assert.Null(AssigneeOf(await ReadWorkAsync(work)));
    }

    [Fact]
    public async Task ThePreviewSaysWhyWorkIsSkipped()
    {
        await GoToAsync(At(Tomorrow));
        await AddDayShiftAsync(Member);
        await SetModeAsync("Proposal");
        var team = await CreateTeamAsync();
        var plan = await PreviewAsync(await AddWorkAsync(), await AddWorkAsync(minutes: null), await AddWorkAsync(team));

        Assert.Equal(
            [null, "schedule.estimate_missing", "schedule.no_permission"],
            ItemsOf(plan).Select(row => row.GetProperty("refusal").GetString()));
    }

    [Fact]
    public async Task ATechnicianDoesNotDispatch()
    {
        var question = new { facilityId = Organization.FacilityId, workOrderIds = new[] { await AddWorkAsync() } };
        Assert.Equal(
            HttpStatusCode.Forbidden, (await Technician.PostAsync("dispatch/preview", question)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Technician.PutAsync(
            $"assignment-policies/{Organization.FacilityId}", new { version = 0, mode = "Automatic" })).Status);
    }

    private async Task<JsonElement> PreviewAsync(params Guid[] works)
    {
        var plan = await Planner.PostAsync(
            "dispatch/preview", new { facilityId = Organization.FacilityId, workOrderIds = works });
        Assert.True(plan.Status == HttpStatusCode.OK, $"preview: {plan.Status} {plan.Body}");
        return plan.Body;
    }

    private Task<Answer> DispatchAsync(JsonElement plan, string? key = null) => Planner.PostAsync("dispatch", new
    {
        facilityId = Organization.FacilityId,
        policyVersion = plan.GetProperty("policyVersion").GetInt32(),
        items = ItemsOf(plan).Select(row => new
        {
            id = row.GetProperty("workOrderId").GetGuid(),
            version = row.GetProperty("version").GetInt32(),
            membershipId = row.GetProperty("person").GetProperty("id").GetGuid(),
            startsAt = row.GetProperty("startsAt").GetDateTimeOffset(),
            minutes = row.GetProperty("minutes").GetInt32(),
        }),
    }, key);
}
