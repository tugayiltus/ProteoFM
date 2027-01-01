using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with two assistants that live in the test. No real server is ever called (ADR-0080).</summary>
public abstract class AssistanceTestBase(DatabaseFixture database, MailFixture mail) : ProcedureBindingTestBase(database)
{
    protected const string Host = "assistant.example.test";
    protected const string SettingsPath = "settings/assistance";

    protected FakeTranscriptionProvider Transcriber { get; } = new();

    protected FakeDraftProvider Drafter { get; } = new();

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?> { ["Federation:ApprovedHosts:31"] = Host };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    protected async Task<Answer> TurnOnAsync(params (string Field, object? Value)[] changes)
    {
        var version = (await Admin.ReadAsync(SettingsPath)).GetProperty("version").GetInt32();
        var saved = await Admin.PutAsync(SettingsPath, Change(version, changes));
        Assert.True(saved.Status == HttpStatusCode.OK, $"settings: {saved.Status} {saved.Body}");
        return saved;
    }

    protected static object Server(bool isOn = true, string? address = $"https://{Host}", string? key = null) =>
        new { isOn, address, key };

    protected static Dictionary<string, object?> Change(int version, params (string Field, object? Value)[] changes) =>
        Changed(
            new Dictionary<string, object?>
            {
                ["transcription"] = Server(),
                ["drafting"] = Server(),
                ["sendsSensitive"] = false,
                ["version"] = version,
            },
            changes);

    /// <summary>
    /// Hands every event of this moment to the worker, also those that wait for a new try. The events of every organization
    /// are taken, so the class of the test runs alone.
    /// </summary>
    protected async Task DeliverAsync(int rounds = 1)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings)
                .AddInMemoryCollection(WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing();
        services.RemoveAll<ITranscriptionProvider>().AddSingleton<ITranscriptionProvider>(Transcriber);
        services.RemoveAll<IDraftProvider>().AddSingleton<IDraftProvider>(Drafter);
        await using var worker = services.BuildServiceProvider(validateScopes: true);
        for (var round = 0; round < rounds; round++)
        {
            await Organization.ExecuteAsync(
                "UPDATE platform.outbox SET available_at = occurred_at WHERE tenant_id = $1 AND processed_at IS NULL",
                Organization.Id);
            while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
            {
            }
        }
    }

    /// <summary>What the worker needs to know besides its database and its mail server.</summary>
    protected virtual IReadOnlyDictionary<string, string?> WorkerSettings { get; } = new Dictionary<string, string?>();
}

/// <summary>Hears what the test says.</summary>
public sealed class FakeTranscriptionProvider : ITranscriptionProvider
{
    public List<TranscriptionCall> Calls { get; } = [];

    public Func<string> Answer { get; set; } = () => "Water is leaking under the sink";

    /// <summary>What somebody else does while the server listens.</summary>
    public Func<Task> Meanwhile { get; set; } = () => Task.CompletedTask;

    public async Task<string> TranscribeAsync(TranscriptionCall order, CancellationToken cancellationToken)
    {
        Calls.Add(order);
        await Meanwhile();
        return Answer();
    }
}

/// <summary>Drafts what the test wants.</summary>
public sealed class FakeDraftProvider : IDraftProvider
{
    public List<DraftCall> Calls { get; } = [];

    public Func<DraftQuestion, DraftAnswer> Answer { get; set; } = _ => new DraftAnswer([], []);

    /// <summary>What somebody else does while the server thinks.</summary>
    public Func<Task> Meanwhile { get; set; } = () => Task.CompletedTask;

    public async Task<DraftAnswer> DraftAsync(DraftCall order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        Calls.Add(order);
        await Meanwhile();
        return Answer(order.Question);
    }
}
