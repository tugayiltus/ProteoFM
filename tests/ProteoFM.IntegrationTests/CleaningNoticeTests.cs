using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Who hears of a late round and of a place that was left out. Runs alone, because the worker takes the events and rounds of
/// every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class CleaningNoticeTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : CleaningTestBase(database, storage), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync("UPDATE org.cleaning_rounds SET notice_at = NULL WHERE notice_at IS NOT NULL");
    }

    [Fact]
    public async Task ALateRoundIsToldOnceToThePlannersAndThePeopleOfTheOpenPlaces()
    {
        var round = await StartedCleaningAsync(Places[0], Places[1]);
        await CleanAsync(round, 0);
        Assert.Equal(0, await RemindAsync());
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        await Task.WhenAll(RemindAsync(), RemindAsync());
        Assert.Equal(0, await RemindAsync());
        await DeliverAsync();

        Assert.Equal(["CleaningRoundLate"], await KindsAsync(Walker));
        var told = Assert.Single(await ListAsync(Planner));
        Assert.Equal(("CleaningRoundLate", "ZONE"), (TextOf(told, "kind"), TextOf(told, "title")));
        Assert.Equal(IdOf(round), told.GetProperty("cleaningRoundId").GetGuid());
        var sent = Assert.Single(await mail.WaitAsync(Technician.Email, 1));
        Assert.Contains("ZONE", sent.Text, StringComparison.Ordinal);
        Assert.Contains($"https://fm.example.test/cleaning/rounds/{IdOf(round)}", sent.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARoundThatEndedInTimeIsNotLate()
    {
        var round = await StartedCleaningAsync(Places[0]);
        await CleanAsync(round, 0);
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        Assert.Equal(0, await RemindAsync());
        await DeliverAsync();

        Assert.Empty(await KindsAsync(Walker));
        Assert.Empty(await KindsAsync(Planner));
    }

    [Fact]
    public async Task ThePlannersHearOfAPlaceThatWasLeftOut()
    {
        var round = await StartedCleaningAsync(Places[0]);

        await LeaveOutAsync(Walker, round, 0);
        await DeliverAsync();

        var told = Assert.Single(await ListAsync(Planner));
        Assert.Equal("CleaningPlaceLeftOut", TextOf(told, "kind"));
        Assert.Equal(IdOf(round), told.GetProperty("cleaningRoundId").GetGuid());
        Assert.Empty(await KindsAsync(Walker));
    }

    [Fact]
    public async Task WhoeverWantsNoRemindersGetsNone()
    {
        var saved = await Walker.PutAsync(
            "notification-preferences",
            new { comments = true, mentions = true, overdue = false, status = true, email = false });
        Assert.Equal(System.Net.HttpStatusCode.OK, saved.Status);
        await StartedCleaningAsync(Places[0]);
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        await RemindAsync();
        await DeliverAsync();

        Assert.Empty(await KindsAsync(Walker));
        Assert.Equal(["CleaningRoundLate"], await KindsAsync(Planner));
    }

    [Fact]
    public async Task ARoundThatNobodyBeganGetsOneMakeUpRoundAlsoWithTwoWorkers()
    {
        var missed = await MissedCleaningAsync();

        await Task.WhenAll(RemindAsync(), RemindAsync());
        Assert.Equal(0, await RemindAsync());

        var after = await CleaningAsync(missed);
        Assert.Equal("Missed", StateOf(after));
        var made = await CleaningAsync(after.GetProperty("makeUpRoundId").GetGuid());
        Assert.Equal(("NotStarted", "Waiting"), (TextOf(ItemOf(made), "repeats"), StateOf(made)));
        Assert.Equal(missed, ItemOf(made).GetProperty("repeatsRoundId").GetGuid());
        Assert.Equal(JsonValueKind.Null, made.GetProperty("createdByName").ValueKind);
        Assert.Equal(
            StopsOf(after).Select(stop => TextOf(stop.GetProperty("stop"), "assigneeName")),
            StopsOf(made).Select(stop => TextOf(stop.GetProperty("stop"), "assigneeName")));
        Assert.Equal(2L, await RoundCountAsync());

        // A place that is left out there makes no further round.
        await LeaveOutAsync(Walker, made, 0);
        await CleanAsync(made, 1);
        Assert.Equal("Incomplete", StateOf(await CleaningAsync(made)));
        Assert.Equal(2L, await RoundCountAsync());
        var row = Assert.Single((await Planner.ReadAsync("reports/cleaning")).EnumerateArray());
        Assert.Equal(
            (1, 0, 2, 0, 1),
            (row.GetProperty("rounds").GetInt32(), row.GetProperty("completeRounds").GetInt32(),
                row.GetProperty("planned").GetInt32(), row.GetProperty("done").GetInt32(),
                row.GetProperty("madeUp").GetInt32()));
    }

    [Fact]
    public async Task AMissedMakeUpRoundMakesNoFurtherOne()
    {
        var missed = await MissedCleaningAsync();
        Assert.Equal(1, await RemindAsync());
        var made = (await CleaningAsync(missed)).GetProperty("makeUpRoundId").GetGuid();
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        Assert.Equal(1, await RemindAsync());

        var after = await CleaningAsync(made);
        Assert.Equal("Missed", StateOf(after));
        Assert.Equal(JsonValueKind.Null, after.GetProperty("makeUpRoundId").ValueKind);
        Assert.Equal(2L, await RoundCountAsync());
    }

    [Fact]
    public async Task ALateRoundThatSomebodyBeganGetsNoMakeUpRound()
    {
        var round = await StartedCleaningAsync(Places[0]);
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));

        Assert.Equal(1, await RemindAsync());

        Assert.Equal(JsonValueKind.Null, (await CleaningAsync(round)).GetProperty("makeUpRoundId").ValueKind);
        Assert.Equal(1L, await RoundCountAsync());
    }

    /// <summary>The worker did not run while the window was open. Otherwise a long standstill would end in a heap of rounds.</summary>
    [Fact]
    public async Task ARoundThatAStandstillMadeTooLateGetsNoMakeUpRound()
    {
        await AddCleaningAsync(places: Places[0]);
        await GoToAsync(At(Today.AddDays(1), Morning + (2 * Hour)));
        await SweepAsync();

        Assert.Equal(1, await RemindAsync());

        Assert.Equal(1L, await RoundCountAsync());
    }

    /// <summary>Whoever began at the last moment and waited for the worker read the time before the window ended.</summary>
    [Fact]
    public async Task ARoundThatIsMadeUpForCannotBeginAnyMore()
    {
        var missed = await MissedCleaningAsync();
        await RemindAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(-5));
        var round = await CleaningAsync(missed);

        var place = StopOf(round, 0).GetProperty("path").EnumerateArray().Last().GetString()!;

        Assert.Equal(Missed, (await ConfirmAsync(Walker, round, 0, CodeOf(place))).Refusal);
    }

    /// <summary>A planned round of two places whose window has just ended, and nobody came.</summary>
    private async Task<Guid> MissedCleaningAsync()
    {
        var program = (await AddCleaningAsync(places: [Places[0], Places[1]])).Id;
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        var round = IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync($"{CleaningRounds}?programId={program}"))));
        await GoToAsync(Api.Clock.GetUtcNow().AddMinutes(Hour + 1));
        return round;
    }

    private Task<object?> RoundCountAsync() => Organization.ExecuteAsync(
        "SELECT count(*) FROM org.cleaning_rounds WHERE tenant_id = $1", Organization.Id);

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(OrganizationClient person) =>
        ItemsOf(await person.ReadAsync("notifications"));

    private static async Task<IReadOnlyList<string?>> KindsAsync(OrganizationClient person) =>
        [.. (await ListAsync(person)).Select(row => TextOf(row, "kind"))];

    /// <summary>How many late rounds of this organization the worker handled. It also takes those that other tests left.</summary>
    private async Task<long> RemindAsync()
    {
        var before = await DueNoticeCountAsync();
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<CleaningDelaySweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be sent", StringComparison.Ordinal));
        return before - await DueNoticeCountAsync();
    }

    private async Task<long> DueNoticeCountAsync() => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.cleaning_rounds WHERE tenant_id = $1 AND notice_at <= $2",
        Organization.Id, Api.Clock.GetUtcNow()))!;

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
