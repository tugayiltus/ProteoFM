using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class SessionTests(DatabaseFixture database) : IDisposable
{
    private const string Me = "/api/v1/me";
    private const string SwitchOrganization = "/api/v1/auth/organization";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task AnonymousRequestIsRejectedWithACode()
    {
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();

        using var response = await browser.GetAsync(Me);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.required", await BrowserClient.ReadCodeAsync(response));
    }

    [Fact]
    public async Task SessionEndsAfterEightIdleHours()
    {
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAdminAsync(api, await TestOrganization.CreateAsync(database));

        api.Clock.Advance(TimeSpan.FromHours(8) + TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task AnInstallationCanShortenBothLimits()
    {
        await using var api = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?>
            {
                ["Session:IdleMinutes"] = "15",
                ["Session:AbsoluteMinutes"] = "30",
            },
        };
        var organization = await TestOrganization.CreateAsync(database);
        using var idle = await SignInAdminAsync(api, organization);
        using var busy = await SignInAdminAsync(api, organization);

        api.Clock.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(busy));
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(idle));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(busy));
        api.Clock.Advance(TimeSpan.FromMinutes(12));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(busy));
        api.Clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(busy));
    }

    [Theory]
    [InlineData("IdleMinutes", "0")]
    [InlineData("IdleMinutes", "601")]
    [InlineData("AbsoluteMinutes", "1441")]
    public async Task ASessionWithoutASensibleLimitStopsTheStart(string name, string minutes)
    {
        await using var api = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?> { [$"Session:{name}"] = minutes },
        };

        var error = Assert.ThrowsAny<Exception>(api.CreateBrowser);

        Assert.Contains(name, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ActivityExtendsTheSessionButNeverPastTenHours()
    {
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAdminAsync(api, await TestOrganization.CreateAsync(database));

        api.Clock.Advance(TimeSpan.FromHours(5));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(browser));
        api.Clock.Advance(TimeSpan.FromHours(4));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(browser));
        api.Clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task SwitchingDoesNotExtendTheTenHours()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAdminAsync(api, organization);

        api.Clock.Advance(TimeSpan.FromHours(7));
        using var response = await browser.PostAsync(SwitchOrganization, new { organizationId = organization.Id });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        api.Clock.Advance(TimeSpan.FromHours(3) + TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task ParallelSwitchesOfOneSessionStartOnlyOne()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAdminAsync(api, organization);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(
            _ => browser.PostAsync(SwitchOrganization, new { organizationId = organization.Id })));

        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.sessions WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task SwitchDoesNotOutliveAPasswordChangeAtTheSameTime()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAdminAsync(api, organization);
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var change = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        // A password change locks the account first and ends the sessions afterwards.
        await RunAsync(connection, "SELECT id FROM identity.users WHERE email = $1 FOR UPDATE", organization.AdminEmail);
        var switching = browser.PostAsync(SwitchOrganization, new { organizationId = organization.Id });
        await Task.WhenAny(switching, Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
        await RunAsync(
            connection, "DELETE FROM identity.sessions WHERE user_id = (SELECT id FROM identity.users WHERE email = $1)",
            organization.AdminEmail);
        await change.CommitAsync(TestContext.Current.CancellationToken);

        using var response = await switching;
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.sessions WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task RevokedMembershipEndsAccessOnTheNextRequest()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var email = $"planner@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Planner);
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAsync(api, organization, email);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(browser));

        await organization.DeactivateMemberAsync(email);

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task SignOutEndsTheSessionOnTheServer()
    {
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAdminAsync(api, await TestOrganization.CreateAsync(database));
        using var copy = api.CreateBrowser();
        copy.SessionKey = browser.SessionKey;

        using var response = await browser.PostAsync("/api/v1/auth/sign-out");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(copy));
    }

    [Fact]
    public async Task SessionSurvivesARestart()
    {
        var organization = await TestOrganization.CreateAsync(database);
        string? key;
        await using (var first = new ApiHost(database, keys))
        {
            using var before = await SignInAdminAsync(first, organization);
            key = before.SessionKey;
        }

        await using var second = new ApiHost(database, keys);
        using var after = second.CreateBrowser();
        after.SessionKey = key;

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(after));
    }

    [Fact]
    public async Task DatabaseNeverHoldsTheUsableSessionKey()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAdminAsync(api, organization);

        var row = (string?)await organization.ExecuteAsync(
            "SELECT s::text FROM identity.sessions s WHERE tenant_id = $1", organization.Id);

        Assert.DoesNotContain(browser.SessionKey!, row!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SwitchingOrganizationReplacesTheSession()
    {
        var first = await TestOrganization.CreateAsync(database);
        var second = await TestOrganization.CreateAsync(database);
        await second.AddMemberAsync(first.AdminEmail, Role.Requester);
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAdminAsync(api, first);
        using var previous = api.CreateBrowser();
        previous.SessionKey = browser.SessionKey;

        using var response = await browser.PostAsync(SwitchOrganization, new { organizationId = second.Id });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(previous));
        var me = await browser.GetJsonAsync(Me);
        Assert.Equal(second.Id, me.GetProperty("organization").GetProperty("id").GetGuid());
        var site = Assert.Single(me.GetProperty("permissions").EnumerateArray(),
            item => item.GetProperty("permission").GetString() == nameof(Permission.CreateRequests));
        Assert.Equal([second.FacilityId], site.GetProperty("facilityIds").EnumerateArray().Select(id => id.GetGuid()));
        Assert.DoesNotContain(me.GetProperty("permissions").EnumerateArray(),
            item => item.GetProperty("permission").GetString() == nameof(Permission.ManageMembers));
    }

    [Fact]
    public async Task SwitchingToAForeignOrganizationKeepsTheSession()
    {
        var own = await TestOrganization.CreateAsync(database);
        var foreign = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var browser = await SignInAdminAsync(api, own);

        using var response = await browser.PostAsync(SwitchOrganization, new { organizationId = foreign.Id });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var me = await browser.GetJsonAsync(Me);
        Assert.Equal(own.Id, me.GetProperty("organization").GetProperty("id").GetGuid());
        Assert.Equal([own.Id], me.GetProperty("organizations").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid()));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task RunAsync(NpgsqlConnection connection, string sql, string email)
    {
        await using var command = new NpgsqlCommand(sql, connection) { Parameters = { new() { Value = email } } };
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<HttpStatusCode> StatusAsync(BrowserClient browser)
    {
        using var response = await browser.GetAsync(Me);
        return response.StatusCode;
    }

    private static Task<BrowserClient> SignInAdminAsync(ApiHost api, TestOrganization organization) =>
        SignInAsync(api, organization, organization.AdminEmail);

    private static async Task<BrowserClient> SignInAsync(ApiHost api, TestOrganization organization, string email)
    {
        var browser = api.CreateBrowser();
        using var response = await browser.SignInAsync(organization.Slug, email, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return browser;
    }
}
