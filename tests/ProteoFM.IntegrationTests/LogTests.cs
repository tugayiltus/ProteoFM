using System.Collections.Concurrent;
using System.Net;
using System.Text;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TypicalRequestsLeaveNothingPrivateInTheLog(bool databaseAnswers)
    {
        using var logs = new LogRecorder();
        var organization = await TestOrganization.CreateAsync(database);
        var adapter = new KeyValuePair<string, string?>("Sms:Adapter", "Test");
        await using var api = new ApiHost(database, keys) { Settings = new Dictionary<string, string?>([adapter]) };
        using var browser = await api.SignInAsync(organization);
        await using var broken = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?>([adapter, new("Database:Port", "1")]),
        };
        logs.Listen(databaseAnswers ? api.Services : broken.Services);
        // Without a database each of these requests ends in an exception.
        using var visitor = databaseAnswers ? api.CreateBrowser() : broken.CreateBrowser();
        var root = $"/api/v1/orgs/{organization.Id}";
        const string Typed = "typed-pass-phrase";
        const string Link = "reset-link-value";
        const string Invitation = "invitation-code-value";
        const string Search = "searched-person";
        const string FileName = "private-plan";
        const string Broken = "unfinished-text";
        const string Phone = "+12025550187";
        const string PhoneCode = "typed-phone-code";

        await SendAsync("/api/v1/auth/local/sign-in", new { organization = organization.Slug, email = organization.AdminEmail, password = Typed });
        await SendAsync("/api/v1/auth/password/forgot", new { organization = organization.Slug, email = organization.AdminEmail });
        await SendAsync("/api/v1/auth/password/reset", new { organization = organization.Slug, userId = Guid.NewGuid(), token = Link, newPassword = Typed });
        await SendAsync("/api/v1/invitations/accept", new { code = Invitation, displayName = Search, password = Typed });
        await SendAsync("/api/v1/auth/local/sign-in", new StringContent($"{{\"email\":\"{Broken}", Encoding.UTF8, "application/json"));
        await SendAsync("/api/v1/invitations/address", new { code = Invitation, email = organization.AdminEmail });
        await SendAsync("/api/v1/join/phone-code", new { code = Invitation, phone = Phone });
        await SendAsync("/api/v1/join/request", new { code = Invitation, phone = Phone, phoneCode = PhoneCode });
        visitor.SessionKey = browser.SessionKey;
        await SendAsync($"{root}/invitations", new { email = string.Empty, phone = Phone, grants = Array.Empty<object>() });
        using var numbered = databaseAnswers
            ? await visitor.PutAsync("/api/v1/profile/phone", new { phone = Phone })
            : await visitor.PostWithoutTokenAsync("/api/v1/profile/phone/confirm", new { code = Phone });
        await SendAsync("/api/v1/profile/phone/confirm", new { code = PhoneCode });
        using var picture = new ByteArrayContent([1, 2, 3]);
        var upload = $"{root}/assets/{Guid.NewGuid()}/files?name={FileName}.pdf";
        using var uploaded = databaseAnswers
            ? await visitor.PostAsync(upload, picture)
            : await visitor.PostWithoutTokenAsync(upload, picture);
        using var found = await visitor.GetAsync($"{root}/members?search={Search}");
        using var missing = await visitor.GetAsync($"/api/v1/{FileName}?email={organization.AdminEmail}");

        Assert.Equal(databaseAnswers ? HttpStatusCode.OK : HttpStatusCode.InternalServerError, found.StatusCode);
        Assert.True(!databaseAnswers || numbered.StatusCode == HttpStatusCode.OK);
        var written = databaseAnswers ? "/api/v1/auth/password/reset" : "unhandled exception";
        Assert.Contains(logs.Lines, line => line.Contains(written, StringComparison.Ordinal));
        string[] secrets =
        [
            Typed, TestOrganization.Password, Link, Invitation, Search, FileName, Broken, organization.AdminEmail,
            Phone.TrimStart('+'), PhoneCode,
            browser.SessionKey!,
        ];
        Assert.All(secrets, secret =>
            Assert.DoesNotContain(logs.Lines, line => line.Contains(secret, StringComparison.OrdinalIgnoreCase)));

        async Task SendAsync(string path, object body)
        {
            // With a session the token needs the database, so without one the request goes out on its own.
            using var response = databaseAnswers || visitor.SessionKey is null
                ? await visitor.PostAsync(path, body)
                : await visitor.PostWithoutTokenAsync(path, body);
            Assert.NotEqual(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task ApiLogsTimeResultAndTraceOfARequestWithoutItsIdentifiers()
    {
        using var log = new RecordingLog();
        await using var api = new ApiHost(database, keys);
        await using var recorded = api.WithWebHostBuilder(host => host.ConfigureLogging(logging => logging.AddProvider(log)));
        using var client = recorded.CreateClient();
        var organization = Guid.NewGuid();

        using var response = await client.GetAsync(
            new Uri($"https://localhost/api/v1/orgs/{organization}/auth-providers"), TestContext.Current.CancellationToken);

        var line = Assert.Single(log.Lines, line => line.StartsWith("GET /api/v1/orgs/{orgId", StringComparison.Ordinal));
        Assert.Matches(@"/auth-providers/? 401 [0-9.]+ ms, trace [0-9a-f]{32} $", line);
        Assert.DoesNotContain(log.Lines, line => line.Contains($"{organization}", StringComparison.Ordinal));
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
