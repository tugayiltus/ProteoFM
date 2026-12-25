using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules;
using ProteoFM.Modules.Platform;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because a worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class OutboxTests(DatabaseFixture database) : IDisposable
{
    private const string EventType = "test.happened";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TwoWorkersDeliverEachEventOnce()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var events = new List<Guid>();
        for (var number = 0; number < 30; number++)
        {
            events.Add(await PublishAsync(organization));
        }

        var consumer = new RecordingConsumer("first");
        await using var one = CreateWorker(new TestClock(), consumer);
        await using var two = CreateWorker(new TestClock(), consumer);
        await Task.WhenAll(DrainAsync(one), DrainAsync(two));

        Assert.All(events, id => Assert.Equal(1, consumer.Count(id)));
        Assert.Equal(30L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND processed_at IS NOT NULL", organization.Id));
    }

    [Fact]
    public async Task FailingEventWaitsLongerEachTimeAndIsThenDeadLettered()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var id = await PublishAsync(organization);
        var clock = new TestClock();
        var consumer = new RecordingConsumer("first") { Fails = _ => true };
        await using var worker = CreateWorker(clock, consumer);

        await DrainAsync(worker);
        Assert.Equal(1, consumer.Count(id));
        await DrainAsync(worker);
        Assert.Equal(1, consumer.Count(id));

        for (var round = 0; round < 20; round++)
        {
            clock.Advance(TimeSpan.FromHours(2));
            await DrainAsync(worker);
        }

        Assert.Equal(OutboxProcessor.MaxAttempts, consumer.Count(id));
        Assert.Equal(true, await organization.ExecuteAsync(
            "SELECT dead_lettered_at IS NOT NULL AND processed_at IS NULL FROM platform.outbox WHERE id = $1", id));
        var error = (string)(await organization.ExecuteAsync("SELECT last_error FROM platform.outbox WHERE id = $1", id))!;
        Assert.DoesNotContain(RecordingConsumer.PrivateText, error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConsumerThatSucceededIsNotRepeatedWhenAnotherFails()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var id = await PublishAsync(organization);
        var clock = new TestClock();
        var steady = new RecordingConsumer("a-steady");
        var flaky = new RecordingConsumer("b-flaky") { Fails = count => count == 1 };
        await using var worker = CreateWorker(clock, steady, flaky);

        await DrainAsync(worker);
        clock.Advance(TimeSpan.FromHours(2));
        await DrainAsync(worker);

        Assert.Equal(1, steady.Count(id));
        Assert.Equal(2, flaky.Count(id));
    }

    [Fact]
    public async Task EventOfACrashedWorkerIsTakenOverAfterItsLease()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var id = await PublishAsync(organization);
        await organization.ExecuteAsync(
            "UPDATE platform.outbox SET attempts = 1, lease_id = gen_random_uuid(), "
            + "leased_until = now() + interval '1 minute' WHERE id = $1", id);
        var clock = new TestClock();
        var consumer = new RecordingConsumer("first");
        await using var worker = CreateWorker(clock, consumer);

        await DrainAsync(worker);
        Assert.Equal(0, consumer.Count(id));
        clock.Advance(TimeSpan.FromMinutes(5));
        await DrainAsync(worker);

        Assert.Equal(1, consumer.Count(id));
    }

    [Fact]
    public async Task DeadLettersAreListedAndCanBeRetried()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var id = await PublishAsync(organization);
        await organization.ExecuteAsync(
            "UPDATE platform.outbox SET attempts = 8, dead_lettered_at = now(), last_error = 'Boom' WHERE id = $1", id);

        var (listCode, list) = await RunCliAsync("dead-letters", "--slug", organization.Slug);
        Assert.Equal(MigratorCli.Success, listCode);
        Assert.Contains($"{id}", list, StringComparison.Ordinal);
        Assert.Contains("Boom", list, StringComparison.Ordinal);

        var (retryCode, _) = await RunCliAsync("retry-dead-letters", "--slug", organization.Slug);
        Assert.Equal(MigratorCli.Success, retryCode);
        var consumer = new RecordingConsumer("first");
        await using var worker = CreateWorker(new TestClock(), consumer);
        await DrainAsync(worker);
        Assert.Equal(1, consumer.Count(id));
    }

    [Fact]
    public async Task StatusTellsHowOldLateAndFailedEventsAre()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var clock = new TestClock();
        await using var worker = CreateWorker(clock, new RecordingConsumer("first") { Fails = _ => true });
        var processor = worker.GetRequiredService<OutboxProcessor>();
        await UseAllAttemptsAsync(worker, clock);
        var before = await processor.GetStatusAsync(Token);

        // Events carry the real time, so the second part starts with a clock that was not moved yet.
        var later = new TestClock();
        await using var second = CreateWorker(later, new RecordingConsumer("first") { Fails = _ => true });
        processor = second.GetRequiredService<OutboxProcessor>();
        await PublishAsync(organization);
        later.Advance(TimeSpan.FromHours(3));
        var waiting = await processor.GetStatusAsync(Token);
        await UseAllAttemptsAsync(second, later);
        var failed = await processor.GetStatusAsync(Token);

        Assert.Equal(0, before.Waiting);
        Assert.Equal(1, waiting.Waiting);
        Assert.InRange(waiting.OldestAge, TimeSpan.FromHours(2.9), TimeSpan.FromHours(3.1));
        Assert.InRange(waiting.Lag, TimeSpan.FromHours(2.9), TimeSpan.FromHours(3.1));
        Assert.Equal(new OutboxStatus(0, TimeSpan.Zero, TimeSpan.Zero, before.DeadLetters + 1), failed);
    }

    [Fact]
    public async Task WorkerRoleCannotRewriteAnEvent()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await PublishAsync(organization);
        await using var connection = await DatabaseFixture.OpenAsync(database.WorkerConnection);
        await using var command = new NpgsqlCommand("UPDATE platform.outbox SET payload = '{}'", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task ProfileChangeTravelsFromTheApiThroughTheRunningWorker()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();
        using var signIn = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        using var change = await browser.PutAsync(
            "/api/v1/profile", new { displayName = "Changed", locale = "de", timeZone = "UTC", version = 1 });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        using var worker = WorkerHost.Build(
            [.. database.WorkerSettings.Append(new("DataProtection:KeysPath", keys))
                .Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        const string Delivered = "SELECT count(*) FROM platform.audit_events delivered JOIN platform.audit_events changed "
            + "ON changed.correlation_id = delivered.correlation_id AND changed.action = 'profile.updated' "
            + "WHERE delivered.tenant_id = $1 AND delivered.action = 'profile.update_delivered'";
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!1L.Equals(await organization.ExecuteAsync(Delivered, organization.Id)) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, Token);
        }

        await worker.StopAsync(Token);
        Assert.Equal(1L, await organization.ExecuteAsync(Delivered, organization.Id));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task<Guid> PublishAsync(TestOrganization organization)
    {
        var id = Guid.CreateVersion7();
        await organization.ExecuteAsync(
            "INSERT INTO platform.outbox (id, tenant_id, type, payload, deduplication_key, occurred_at, available_at, "
            + "attempts) VALUES ($1, $2, $3, '{}', $4, now(), now() - interval '1 second', 0)",
            id, organization.Id, EventType, $"{id}");
        return id;
    }

    private static async Task UseAllAttemptsAsync(ServiceProvider worker, TestClock clock)
    {
        for (var round = 0; round < OutboxProcessor.MaxAttempts; round++)
        {
            await DrainAsync(worker);
            clock.Advance(TimeSpan.FromHours(2));
        }
    }

    private static async Task DrainAsync(ServiceProvider worker)
    {
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker(TestClock clock, params IOutboxConsumer[] consumers)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing();
        foreach (var consumer in consumers)
        {
            services.AddSingleton(consumer);
        }

        return services.BuildServiceProvider(validateScopes: true);
    }

    private async Task<(int ExitCode, string Output)> RunCliAsync(params string[] args)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(database.OwnerSettings).Build();
        await using var output = new StringWriter();
        var exitCode = await MigratorCli.RunAsync(args, configuration, TextReader.Null, output, Token);
        return (exitCode, output.ToString());
    }

    private sealed class RecordingConsumer(string name) : IOutboxConsumer
    {
        public const string PrivateText = "ayse@example.test";
        private readonly ConcurrentDictionary<Guid, int> counts = new();

        public string Name => name;

        public string EventType => OutboxTests.EventType;

        public Func<int, bool> Fails { get; init; } = _ => false;

        public int Count(Guid id) => counts.GetValueOrDefault(id);

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            var count = counts.AddOrUpdate(message.Id, 1, (_, current) => current + 1);
            return Fails(count) ? throw new InvalidOperationException(PrivateText) : Task.CompletedTask;
        }
    }
}
