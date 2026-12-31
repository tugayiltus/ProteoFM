using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Translations;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization that writes Turkish and translates into English, with a provider that lives in the test.</summary>
public abstract class TranslationTestBase(DatabaseFixture database, MailFixture mail) : ProcedureBindingTestBase(database)
{
    protected const string Host = "translate.example.test";
    protected const string SettingsPath = "settings/translations";
    protected const string GlossaryPath = "settings/translations/glossary";

    private static readonly string[] English = ["en"];

    protected FakeTranslationProvider Provider { get; } = new();

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?> { ["Federation:ApprovedHosts:30"] = Host };

    /// <summary>What the worker needs to know besides its database and its mail server.</summary>
    protected virtual IReadOnlyDictionary<string, string?> WorkerSettings { get; } = new Dictionary<string, string?>();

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

    protected static Dictionary<string, object?> Change(int version, params (string Field, object? Value)[] changes) =>
        Changed(
            new Dictionary<string, object?>
            {
                ["isOn"] = true,
                ["sourceLanguage"] = "tr",
                ["targetLanguages"] = English,
                ["provider"] = "LibreTranslate",
                ["address"] = $"https://{Host}",
                ["needsReview"] = false,
                ["sendsSensitive"] = false,
                ["version"] = version,
            },
            changes);

    protected static async Task<IReadOnlyList<JsonElement>> ReadAsync(
        OrganizationClient person, string kind, Guid id, string language = "en")
    {
        ArgumentNullException.ThrowIfNull(person);
        var answer = await person.PostAsync("translations/read", new { items = new[] { new { kind, id } }, language });
        Assert.True(answer.Status == HttpStatusCode.OK, $"read: {answer.Status} {answer.Body}");
        return [.. answer.Body.EnumerateArray()];
    }

    protected static async Task<JsonElement> ReadOneAsync(OrganizationClient person, string kind, Guid id) =>
        Assert.Single(await ReadAsync(person, kind, id));

    protected static string? State(JsonElement item) => TextOf(item, "state");

    protected static string? Field(JsonElement item, string side, string name) => TextOf(item.GetProperty(side), name);

    /// <summary>Asks, lets the worker answer and asks again.</summary>
    protected async Task<JsonElement> TranslateAsync(OrganizationClient person, string kind, Guid id)
    {
        await ReadAsync(person, kind, id);
        await DeliverAsync();
        return await ReadOneAsync(person, kind, id);
    }

    /// <summary>Hands every event of this moment to the worker, also those that wait for a new try.</summary>
    protected async Task DeliverAsync(bool isFake = true)
    {
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET available_at = occurred_at WHERE tenant_id = $1 AND processed_at IS NULL",
            Organization.Id);
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings)
                .AddInMemoryCollection(WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing();
        if (isFake)
        {
            services.RemoveAll<ITranslationProvider>().AddSingleton<ITranslationProvider>(Provider);
        }

        await using var worker = services.BuildServiceProvider(validateScopes: true);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    protected async Task<int> CountAsync() => (int)(await Organization.ExecuteAsync(
        "SELECT count(*)::int FROM org.translations WHERE tenant_id = $1", Organization.Id))!;
}

/// <summary>Puts the language in front of every text, so that a test sees what was sent and what came back.</summary>
public sealed class FakeTranslationProvider : ITranslationProvider
{
    public TranslationProviderKind Kind => TranslationProviderKind.LibreTranslate;

    public List<TranslationCall> Calls { get; } = [];

    /// <summary>Changes the answer, or fails.</summary>
    public Func<string, string> Answer { get; set; } = text => $"In English: {text}";

    /// <summary>What somebody else does while the server thinks.</summary>
    public Func<Task> Meanwhile { get; set; } = () => Task.CompletedTask;

    public async Task<IReadOnlyList<string>> TranslateAsync(TranslationCall order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        Calls.Add(order);
        await Meanwhile();
        return [.. order.Texts.Select(Answer)];
    }
}
