using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class ProfileTests(DatabaseFixture database) : IDisposable
{
    private const string Profile = "/api/v1/profile";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UpdateIsSavedWithOneAuditEventAndOneOutboxEvent()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);

        using var response = await browser.PutAsync(Profile, Change("Ayşe Yılmaz", 1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await browser.GetJsonAsync(Profile);
        Assert.Equal("Ayşe Yılmaz", saved.GetProperty("displayName").GetString());
        Assert.Equal("tr", saved.GetProperty("locale").GetString());
        Assert.Equal("Europe/Istanbul", saved.GetProperty("timeZone").GetString());
        Assert.Equal(2, saved.GetProperty("version").GetInt32());
        Assert.Equal((1L, 1L), await CountEventsAsync(organization));
    }

    [Fact]
    public async Task StaleVersionLeavesNoEventAndDoesNotUseUpTheKey()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);

        using var stale = await browser.PutAsync(Profile, Change("Stale", 7), "key-1");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("version.conflict", await BrowserClient.ReadCodeAsync(stale));
        Assert.Equal((0L, 0L), await CountEventsAsync(organization));

        using var current = await browser.PutAsync(Profile, Change("Current", 1), "key-1");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
    }

    [Fact]
    public async Task InvalidFieldsAreReportedByName()
    {
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAsync(api, await TestOrganization.CreateAsync(database));

        using var response = await browser.PutAsync(
            Profile, new { displayName = " ", locale = "xx", timeZone = "Mars/Base", version = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.Equal("validation.failed", problem.GetProperty("code").GetString());
        var errors = problem.GetProperty("errors");
        Assert.Equal("required", errors.GetProperty("displayName")[0].GetString());
        Assert.Equal("not_supported", errors.GetProperty("locale")[0].GetString());
        Assert.Equal("not_supported", errors.GetProperty("timeZone")[0].GetString());
    }

    [Theory]
    [InlineData("Europe/../Europe/Istanbul")]
    [InlineData("./Europe/Istanbul")]
    [InlineData("Europe//Istanbul")]
    [InlineData("Europe/Istanbul\n")]
    public async Task TimeZoneIsNeverUsedAsAFilePath(string timeZone)
    {
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAsync(api, await TestOrganization.CreateAsync(database));

        using var response = await browser.PutAsync(
            Profile, new { displayName = "Name", locale = "tr", timeZone, version = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RepeatedRequestPointsToTheFirstResult()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        using var first = await browser.PutAsync(Profile, Change("Once", 1), "key-1");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var repeat = await browser.PutAsync(Profile, Change("Once", 1), "key-1");

        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        Assert.Equal("idempotency.replayed", await BrowserClient.ReadCodeAsync(repeat));
        Assert.Equal(Profile, repeat.Headers.Location?.OriginalString);
        Assert.Equal((1L, 1L), await CountEventsAsync(organization));
    }

    [Fact]
    public async Task KeyCannotBeReusedForOtherContent()
    {
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAsync(api, await TestOrganization.CreateAsync(database));
        using var first = await browser.PutAsync(Profile, Change("First", 1), "key-1");

        using var other = await browser.PutAsync(Profile, Change("Other", 2), "key-1");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, other.StatusCode);
        Assert.Equal("idempotency.mismatch", await BrowserClient.ReadCodeAsync(other));
    }

    [Fact]
    public async Task RepeatDuringTheFirstRequestIsToldToWait()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        await using var blocker = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand("SELECT 1 FROM identity.users WHERE email = $1 FOR UPDATE", blocker);
        hold.Parameters.AddWithValue(organization.AdminEmail);
        await hold.ExecuteNonQueryAsync(Token);

        // Whichever request takes the key first now waits for the person's row.
        var requests = new[]
        {
            browser.PutAsync(Profile, Change("Once", 1), "key-1"),
            browser.PutAsync(Profile, Change("Once", 1), "key-1"),
        };
        using var waiting = await await Task.WhenAny(requests).WaitAsync(TimeSpan.FromSeconds(15), Token);
        Assert.Equal(HttpStatusCode.Conflict, waiting.StatusCode);
        Assert.Equal("idempotency.in_progress", await BrowserClient.ReadCodeAsync(waiting));

        await transaction.RollbackAsync(Token);
        var responses = await Task.WhenAll(requests);
        Assert.Contains(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal((1L, 1L), await CountEventsAsync(organization));
    }

    [Fact]
    public async Task ParallelChangesOfOneVersionSaveOnlyOne()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(number => browser.PutAsync(Profile, Change($"Name {number}", 1))));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal((1L, 1L), await CountEventsAsync(organization));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static object Change(string displayName, int version) =>
        new { displayName, locale = "tr", timeZone = "Europe/Istanbul", version };

    private static async Task<BrowserClient> SignInAsync(ApiHost api, TestOrganization organization)
    {
        var browser = api.CreateBrowser();
        using var response = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return browser;
    }

    private static async Task<(long Audit, long Outbox)> CountEventsAsync(TestOrganization organization) => (
        (long)(await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'profile.updated'",
            organization.Id))!,
        (long)(await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = 'profile.updated'",
            organization.Id))!);
}
