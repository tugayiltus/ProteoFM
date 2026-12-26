using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// One organization with files, and workers that run only when a test says so. The workers share the clock of the API
/// and look over the whole database, so the classes run alone.
/// </summary>
public abstract class FileUpkeepTestBase(DatabaseFixture database, StorageFixture storage) : IAsyncLifetime
{
    protected const string Harmless = "%PDF-1.7 harmless";
    protected const string Harmful = "%PDF-1.7 " + FakeScanner.Threat;

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private BrowserClient browser = null!;
    private Guid asset;

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected DatabaseFixture Database { get; } = database;

    protected StorageFixture Storage { get; } = storage;

    protected FakeScanner Scanner { get; } = new();

    protected ApiHost Api { get; private set; } = null!;

    protected TestOrganization Organization { get; private set; } = null!;

    protected OrganizationClient Admin { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Api = new ApiHost(Database, keys) { Settings = Storage.Settings };
        Organization = await TestOrganization.CreateAsync(Database);
        await SignInAsync();
        var category = await Admin.PostAsync("asset-categories", new { code = "P", name = "Pump" });
        var created = await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        });
        asset = created.Id;
    }

    public async ValueTask DisposeAsync()
    {
        browser.Dispose();
        await Api.DisposeAsync();
        await Scanner.DisposeAsync();
        Directory.Delete(keys, recursive: true);
        GC.SuppressFinalize(this);
    }

    protected async Task<Guid> UploadAsync(string content = Harmless)
    {
        using var body = new ByteArrayContent(Encoding.ASCII.GetBytes(content))
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") },
        };
        var file = await Admin.PostAsync($"assets/{asset}/files?name=a.pdf", body);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        return file.Id;
    }

    protected async Task<Guid> UploadPhotoAsync()
    {
        using var body = new ByteArrayContent(TestImages.Photo())
        {
            Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") },
        };
        var file = await Admin.PostAsync($"assets/{asset}/files?name=a.jpg", body);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        return file.Id;
    }

    /// <summary>A session ends after some hours, and these tests move the clock by days.</summary>
    protected async Task SignInAsync()
    {
        browser?.Dispose();
        browser = await Api.SignInAsync(Organization);
        Admin = new OrganizationClient(browser, Organization);
    }

    protected async Task<HttpStatusCode> OpenAsync(Guid file)
    {
        using var answer = await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/files/{file}/content");
        return answer.StatusCode;
    }

    protected async Task<(string State, int Attempts)> StateAsync(Guid file)
    {
        var state = await ReadAsync("SELECT scan_state || ' ' || scan_attempts FROM org.files WHERE id = $1", file);
        var parts = ((string)state!).Split(' ');
        return (parts[0], int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
    }

    protected Task<object?> ReadAsync(string sql, params object[] values) => Organization.ExecuteAsync(sql, values);

    protected Task<object?> CountAsync(string action, Guid subject) => ReadAsync(
        "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = $2 AND subject_id = $3",
        Organization.Id, action, subject);

    protected string KeyOf(Guid file) => $"{Organization.Id}/{file}";

    protected string PreviewKeyOf(Guid file) => KeyOf(file) + "-thumbnail";

    /// <summary>The services of one worker process.</summary>
    /// <param name="settings">Replace the store or the scanner.</param>
    /// <param name="change">Replaces services, to break something at a chosen point.</param>
    protected ServiceProvider CreateWorker(
        IReadOnlyDictionary<string, string?>? settings = null, Action<IServiceCollection>? change = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Storage.Settings)
                .AddInMemoryCollection(Scanner.Settings).AddInMemoryCollection(settings ?? Storage.Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing()
            .AddFileUpkeep();
        change?.Invoke(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    protected async Task<int> ScanAsync(IReadOnlyDictionary<string, string?>? settings = null)
    {
        await using var worker = CreateWorker(settings);
        return await worker.GetRequiredService<FileScanSweep>().RunAsync(Token);
    }

    protected async Task CleanUpAsync(IReadOnlyDictionary<string, string?>? settings = null)
    {
        await using var worker = CreateWorker(settings);
        await worker.GetRequiredService<FileCleanup>().RunAsync(Token);
    }

    protected async Task DeliverAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }
}
