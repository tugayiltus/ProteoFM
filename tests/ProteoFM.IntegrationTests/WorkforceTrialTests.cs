using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the sites of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class WorkforceTrialTests(DatabaseFixture database) : ScheduleTestBase(database)
{
    private const int Days = 30;
    private static readonly (HttpStatusCode, string) Ended = (HttpStatusCode.Forbidden, "trial.ended");

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Trial:Enabled"] = "true",
        ["Trial:Days"] = $"{Days}",
        ["Trial:AtEnd"] = "ReadOnly",
    };

    [Fact]
    public async Task AfterAReadOnlyEndTheScheduleCanOnlyBeRead()
    {
        await AddDayShiftAsync(Member);
        var booking = await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
        var waiting = await AddWorkAsync();
        await SetModeAsync("Automatic");
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        await GoToAsync(At(Today.AddDays(Days + 1)));

        Assert.Equal(Ended, (await TryBookAsync(waiting, Member, At(Tomorrow, Noon))).Refusal);
        Assert.Equal(Ended, (await MoveAsync(Planner, booking, Member, At(Tomorrow, Noon))).Refusal);
        Assert.Equal(Ended, (await Planner.PostAsync("skills", new { name = "Welder", workTypeIds = Array.Empty<Guid>() })).Refusal);
        Assert.Equal(Ended, (await Planner.PutAsync(
            $"workforce/{Member}",
            new { version = 0, skillIds = Array.Empty<Guid>(), workTypeIds = Array.Empty<Guid>() })).Refusal);
        await AssignAutomaticallyAsync();

        Assert.Null(AssigneeOf(await ReadWorkAsync(waiting)));
        Assert.Equal(1, await CountAsync("org.bookings"));
        Assert.Equal((0, Four - Eight), await LoadAsync(Member, Tomorrow));
        Assert.Equal(waiting, WorkOf(Assert.Single(await ReadPoolAsync())));
    }
}
