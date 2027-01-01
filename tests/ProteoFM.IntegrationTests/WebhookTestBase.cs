using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>An outside system that takes messages. It lives in the test, so nothing leaves the computer.</summary>
public abstract class WebhookTestBase(DatabaseFixture database) : IntegrationTestBase(database)
{
    protected const string Deliveries = "integrations/deliveries";
    protected const string Address = "https://erp.example.test/hooks";
    protected static readonly string[] OrderSent = ["OrderSent"];
    private const string InternalHost = "localhost";

    protected const string InternalAddress = $"https://{InternalHost}/hooks";

    private static readonly Dictionary<string, string?> Approved = new()
    {
        ["Federation:ApprovedHosts:30"] = "erp.example.test",
        ["Federation:ApprovedHosts:31"] = InternalHost,
    };

    protected FakeReceiver Receiver { get; } = new();

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings.Concat(Approved));

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    protected async Task<Answer> ChangeWebhookAsync(
        Guid connector, string? address, string[] events, bool newSecret = false) => await Admin.PutAsync(
        $"{Connectors}/{connector}/webhook",
        new { version = await VersionOfAsync("connectors", connector), address, events, newSecret });

    /// <returns>The secret that signs the messages.</returns>
    protected async Task<string> ListenAsync(Connection connection, params string[] events)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return TextOf((await SucceedAsync(ChangeWebhookAsync(connection.Id, Address, events))).Body, "secret")!;
    }

    /// <summary>Hands every event of this moment to the worker.</summary>
    /// <param name="isFake">False for the client of the product, which opens real connections.</param>
    protected async Task DeliverAsync(bool isFake = true)
    {
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET available_at = occurred_at WHERE tenant_id = $1 AND processed_at IS NULL",
            Organization.Id);
        await using var worker = CreateWorker(isFake);
        var processor = worker.GetRequiredService<OutboxProcessor>();
        while (await processor.ProcessBatchAsync(Token) + await processor.ProcessWebhookAsync(Token) > 0)
        {
        }
    }

    protected async Task SweepAsync()
    {
        await using var worker = CreateWorker(isFake: true);
        var sweep = worker.GetRequiredService<IntegrationSweep>();

        // One run ends after a full batch, and the other tests leave more records than that.
        while (await sweep.RunAsync(Token) > 0)
        {
        }
    }

    protected ServiceProvider CreateWorker(bool isFake)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Approved).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .AddOutboxProcessing();

        // The server and the worker share their keys.
        services.RemoveAll<IDataProtectionProvider>()
            .AddSingleton(Api.Services.GetRequiredService<IDataProtectionProvider>());
        if (isFake)
        {
            services.AddHttpClient(WebhookClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Receiver);
            services.AddScoped<IOutboxConsumer, InsideConsumer>();
        }

        return services.BuildServiceProvider(validateScopes: true);
    }
}

/// <summary>Takes an event that stays inside. The worker refuses an event that nobody handles.</summary>
public sealed class InsideConsumer : IOutboxConsumer
{
    public const string Type = "webhook_test.inside";

    public string Name => "webhook_test.inside_consumer";

    public string EventType => Type;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Keeps what it receives and answers what the test says.</summary>
public sealed class FakeReceiver : HttpMessageHandler
{
    public List<Received> Messages { get; } = [];

    /// <summary>The path whose answer waits for <see cref="Release"/>.</summary>
    public string? SlowPath { get; set; }

    /// <summary>Is over as soon as a message to the slow path is here.</summary>
    public TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public (HttpStatusCode Status, string Text) Answer { get; set; } = (HttpStatusCode.OK, "taken");

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Messages.Add(new Received(
            request.RequestUri!, request.Headers.ToDictionary(header => header.Key, header => string.Join(',', header.Value)),
            await request.Content!.ReadAsStringAsync(cancellationToken)));
        if (request.RequestUri!.AbsolutePath == SlowPath)
        {
            Arrived.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }

        return new HttpResponseMessage(Answer.Status) { Content = new StringContent(Answer.Text) };
    }

    public sealed record Received(Uri Address, IReadOnlyDictionary<string, string> Headers, string Text);
}
