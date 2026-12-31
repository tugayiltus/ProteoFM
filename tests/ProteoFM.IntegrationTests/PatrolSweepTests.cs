using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Security;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The points that nobody visited. Runs alone, because the worker takes the events and patrols of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class PatrolSweepTests(DatabaseFixture database, MailFixture mail)
    : PatrolTestBase(database), IClassFixture<MailFixture>
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync("UPDATE org.patrol_rounds SET notice_at = NULL WHERE notice_at IS NOT NULL");
    }

    [Fact]
    public async Task AMissedPointIsRaisedOnceAlsoWhenTheSweepRunsTwice()
    {
        var patrol = await StartedPatrolAsync();
        await PassAsync(patrol, 0);
        await RaiseAsync();
        Assert.Equal(0L, await MissCountAsync());
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        await Task.WhenAll(RaiseAsync(), RaiseAsync());
        await RaiseAsync();
        await DeliverAsync();

        var after = await PatrolAsync(patrol);
        Assert.Equal(1L, await MissCountAsync());
        Assert.False(HasTime(PointsOf(after)[0], "raisedAt"));
        Assert.Equal("NotVisited", TextOf(PointsOf(after)[1], "missedReason"));
        Assert.Equal(1, after.GetProperty("item").GetProperty("missed").GetInt32());
        var told = Assert.Single(await NoticesAsync(Planner));
        Assert.Equal("PatrolPointMissed", TextOf(told, "kind"));
        Assert.Equal(IdOf(patrol), told.GetProperty("patrolRoundId").GetGuid());
        var sent = Assert.Single(await mail.WaitAsync(Organization.AdminEmail, 1));
        Assert.Contains($"https://fm.example.test/security/patrols/{IdOf(patrol)}", sent.Text, StringComparison.Ordinal);
    }

    /// <summary>The planned patrol that nobody began. One message names the patrol, and not one for each point.</summary>
    [Fact]
    public async Task APatrolThatNobodyBeganRaisesEachPointWithOneMessage()
    {
        await AddRouteAsync();
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        await RaiseAsync();
        await RaiseAsync();
        await DeliverAsync();

        Assert.Equal(2L, await MissCountAsync());
        Assert.Single(await NoticesAsync(Planner));
    }

    [Fact]
    public async Task APointThatWasLeftOutIsRaisedWhenThePatrolEndsAndNotAgainLater()
    {
        var patrol = await StartedPatrolAsync();
        await PassAsync(patrol, 0);
        var left = await LeaveOutAsync(Walker, patrol, 1);
        Assert.True(left.Status == HttpStatusCode.OK, $"leave out: {left.Status} {left.Body}");

        Assert.Equal("LeftOut", TextOf(PointsOf(await PatrolAsync(patrol))[1], "missedReason"));
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));
        await RaiseAsync();
        await DeliverAsync();

        Assert.Equal(1L, await MissCountAsync());
        Assert.Single(await NoticesAsync(Planner));
    }

    [Fact]
    public async Task AVisitAfterTheTimeKeepsTheMiss()
    {
        var patrol = await StartedPatrolAsync();
        await PassAsync(patrol, 0);
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));
        await RaiseAsync();

        await PassAsync(patrol, 1);
        await RaiseAsync();

        var yard = PointsOf(await PatrolAsync(patrol))[1];
        Assert.True(HasTime(yard, "visitedAt"));
        Assert.True(HasTime(yard, "raisedAt"));
        Assert.Equal(1L, await MissCountAsync());
        var row = Assert.Single((await Planner.ReadAsync("reports/patrols")).EnumerateArray());
        Assert.Equal((1, 2, 1, 1, 0), CountsOf(row));
    }

    [Fact]
    public async Task APatrolThatWasKeptRaisesNothing()
    {
        var patrol = await StartedPatrolAsync();
        await PassAsync(patrol, 0);
        await PassAsync(patrol, 1);
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        await RaiseAsync();
        await DeliverAsync();

        Assert.Equal(0L, await MissCountAsync());
        Assert.Empty(await NoticesAsync(Planner));
    }

    [Fact]
    public async Task TheReportCountsWhatWasInTimeAndWhatWasMissed()
    {
        var patrol = await StartedPatrolAsync();
        await PassAsync(patrol, 0);
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));
        await RaiseAsync();

        var row = Assert.Single((await Planner.ReadAsync("reports/patrols")).EnumerateArray());

        Assert.Equal("Morning round", TextOf(row, "routeName"));
        Assert.Equal((1, 2, 1, 0, 1), CountsOf(row));
        Assert.Empty((await Planner.ReadAsync($"reports/patrols?facilityId={Guid.NewGuid()}")).EnumerateArray());
        Assert.Equal(Forbidden, (await Walker.GetAsync("reports/patrols")).Refusal);
    }

    private static (int Patrols, int Points, int InTime, int Late, int Missed) CountsOf(JsonElement row) => (
        row.GetProperty("patrols").GetInt32(), row.GetProperty("points").GetInt32(), row.GetProperty("inTime").GetInt32(),
        row.GetProperty("late").GetInt32(), row.GetProperty("missed").GetInt32());

    private static async Task<IReadOnlyList<JsonElement>> NoticesAsync(OrganizationClient person) =>
        ItemsOf(await person.ReadAsync("notifications"));

    private async Task RaiseAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<PatrolSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be raised", StringComparison.Ordinal));
    }

    private async Task DeliverAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddOutboxProcessing()
        .AddDueSweep()
        .BuildServiceProvider(validateScopes: true);
}
