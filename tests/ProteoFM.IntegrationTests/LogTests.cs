using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class LogTests(DatabaseFixture database) : IDisposable
{
    private const string SignInCode = "a-code-that-signs-in";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-logs-").FullName;

    public void Dispose() => Directory.Delete(keys, recursive: true);

    [Fact]
    public async Task ApiDoesNotLogSignInCodesFromAddresses()
    {
        using var log = new RecordingLog();
        await using var api = new ApiHost(database, keys);
        await using var recorded = api.WithWebHostBuilder(host => host.ConfigureLogging(logging => logging.AddProvider(log)));
        using var client = recorded.CreateClient();
        var callback = $"https://localhost/api/v1/auth/oidc/{Guid.NewGuid()}/callback?state=x&code={SignInCode}";

        using var response = await client.GetAsync(new Uri(callback), TestContext.Current.CancellationToken);

        Assert.NotEmpty(log.Lines);
        Assert.DoesNotContain(log.Lines, line => line.Contains(SignInCode, StringComparison.Ordinal));
    }

    private sealed class RecordingLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}
