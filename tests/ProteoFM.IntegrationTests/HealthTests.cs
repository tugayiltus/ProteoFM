using System.Net;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(RunsAlone))]
public sealed class HealthTests(DatabaseFixture database) : IDisposable
{
    private static readonly TimeSpan BeatTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SeveralRounds = TimeSpan.FromSeconds(3);
    private readonly string directory = Directory.CreateTempSubdirectory("proteofm-health-").FullName;

    // Nothing listens on this port.
    private static readonly KeyValuePair<string, string?> Unreachable = new("Database:Port", "1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task ApiIsReadyWhenItReachesTheDatabase()
    {
        await using var api = new ApiHost(database, directory);
        using var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/health/ready"));
    }

    [Fact]
    public async Task ApiWithoutADatabaseIsAliveButNotReady()
    {
        await using var api = new ApiHost(database, directory) { Settings = new Dictionary<string, string?>([Unreachable]) };
        using var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/health/live"));
        using var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("Unhealthy", await ready.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task WorkerShowsThatItReadsTheOutbox()
    {
        var beat = Path.Combine(directory, "beat");
        using var worker = BuildWorker(beat);
        await worker.StartAsync(Token);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(BeatTimeout);
        while (!File.Exists(beat))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }

        var first = File.GetLastWriteTimeUtc(beat);
        while (File.GetLastWriteTimeUtc(beat) == first)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }

        await worker.StopAsync(Token);
    }

    [Fact]
    public async Task WorkerWithoutADatabaseGivesNoSign()
    {
        var beat = Path.Combine(directory, "beat");
        using var worker = BuildWorker(beat, Unreachable);
        await worker.StartAsync(Token);
        await Task.Delay(SeveralRounds, Token);

        Assert.False(File.Exists(beat));
        await worker.StopAsync(Token);
    }

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Token);
        return response.StatusCode;
    }

    private IHost BuildWorker(string beat, params KeyValuePair<string, string?>[] changes)
    {
        var settings = new Dictionary<string, string?>(database.WorkerSettings)
        {
            ["DataProtection:KeysPath"] = directory,
            ["Worker:HeartbeatPath"] = beat,
        };
        foreach (var (key, value) in changes)
        {
            settings[key] = value;
        }

        return WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
    }
}
