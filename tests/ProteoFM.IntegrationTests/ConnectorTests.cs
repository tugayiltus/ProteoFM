using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The key of a connection is shown once, does only what it names, and opens nothing after it was taken back.</summary>
public sealed class ConnectorTests(DatabaseFixture database) : IntegrationTestBase(database)
{
    private const string Self = "integrations/connection";
    private const int LimitOfOneMinute = 5;

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings) { ["Integrations:RequestsPerMinute"] = $"{LimitOfOneMinute}" };

    [Fact]
    public async Task TheKeyIsShownOnceAndOnlyItsHashIsStored()
    {
        using var log = new LogRecorder();
        log.Listen(Api.Services);
        var connection = await ConnectAsync("erp", ["ReadDatasets"]);

        var self = await SucceedAsync(FetchAsync(connection, Self));

        Assert.Equal("erp", TextOf(self.Body, "sourceSystem"));
        Assert.Equal(["ReadDatasets"], TextsOf(self.Body, "scopes"));
        Assert.Equal([Organization.FacilityId.ToString()], TextsOf(self.Body, "facilityIds"));
        var read = await Admin.ReadAsync($"{Connectors}/{connection.Id}");
        Assert.DoesNotContain(connection.Key, read.ToString(), StringComparison.Ordinal);
        Assert.Equal("Active", TextOf(read, "status"));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.connectors WHERE id = $1 AND key_hash = sha256(convert_to($2, 'UTF8'))",
            connection.Id, connection.Key));
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND details::text LIKE '%pfm\\_%'",
            Organization.Id));
        Assert.DoesNotContain(log.Lines, line => line.Contains(connection.Key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OnlyTheAdministratorOfTheWholeOrganizationHandlesConnections()
    {
        var connection = await ConnectAsync();
        foreach (var role in (Role[])[Role.FacilityAdmin, Role.Planner, Role.Purchaser])
        {
            var person = (await SignInAsync($"no-{role}", role)).Client;

            Assert.Equal(Forbidden, (await person.GetAsync(Connectors)).Refusal);
            Assert.Equal(Forbidden, (await person.PostAsync(Connectors, ConnectorOf("other", EveryScope))).Refusal);
            Assert.Equal(
                Forbidden, (await person.PostAsync($"{Connectors}/{connection.Id}/revoke", new { version = 1 })).Refusal);
        }
    }

    [Fact]
    public async Task AWrongKeyAndAKeyOfNobodyGetTheSameAnswer()
    {
        Assert.Equal(InvalidKey, (await CallAsync(HttpMethod.Get, Self, null)).Refusal);
        Assert.Equal(InvalidKey, (await CallAsync(HttpMethod.Get, Self, "something")).Refusal);
        Assert.Equal(InvalidKey, (await CallAsync(HttpMethod.Get, Self, $"pfm_{new string('A', 64)}")).Refusal);
    }

    [Fact]
    public async Task AfterTheRevocationTheNextRequestIsRefused()
    {
        var connection = await ConnectAsync();
        await SucceedAsync(FetchAsync(connection, Self));

        var revoked = await RevokeAsync(connection);

        Assert.Equal("Revoked", TextOf(revoked.Body, "status"));
        Assert.Equal(InvalidKey, (await FetchAsync(connection, Self)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "integration.revoked"),
            (await Admin.PostAsync($"{Connectors}/{connection.Id}/revoke", new { version = revoked.Version })).Refusal);

        // The system may come back with a new connection. The old key stays closed.
        var next = await ConnectAsync();
        await SucceedAsync(FetchAsync(next, Self));
        Assert.Equal(InvalidKey, (await FetchAsync(connection, Self)).Refusal);
    }

    [Fact]
    public async Task ANewKeyClosesTheOneBefore()
    {
        var connection = await ConnectAsync();

        var replaced = ConnectionOf(await SucceedAsync(
            Admin.PostAsync($"{Connectors}/{connection.Id}/key", new { version = 1, validDays = 60 })));

        Assert.Equal(connection.Id, replaced.Id);
        Assert.NotEqual(connection.Key, replaced.Key);
        Assert.Equal(InvalidKey, (await FetchAsync(connection, Self)).Refusal);
        await SucceedAsync(FetchAsync(replaced, Self));
        Assert.Equal(
            Outdated, (await Admin.PostAsync($"{Connectors}/{connection.Id}/key", new { version = 1, validDays = 60 })).Refusal);
    }

    [Fact]
    public async Task AKeyEndsByItself()
    {
        var connection = await ConnectAsync();

        Api.Clock.Advance(TimeSpan.FromDays(30));

        Assert.Equal(InvalidKey, (await FetchAsync(connection, Self)).Refusal);
    }

    [Fact]
    public async Task TooManyRequestsOfOneKeyAreRefusedForTheRestOfTheMinute()
    {
        var connection = await ConnectAsync();
        var other = await ConnectAsync("shop");
        for (var request = 0; request < LimitOfOneMinute; request++)
        {
            await SucceedAsync(FetchAsync(connection, Self));
        }

        Assert.Equal((HttpStatusCode.TooManyRequests, "integration.limit"), (await FetchAsync(connection, Self)).Refusal);
        await SucceedAsync(FetchAsync(other, Self));

        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await SucceedAsync(FetchAsync(connection, Self));
    }

    [Fact]
    public async Task AConnectionNamesItsScopesAndSitesAndHasOneSystemOnce()
    {
        await ConnectAsync();

        Assert.Equal(
            (HttpStatusCode.Conflict, "integration.source_taken"),
            (await Admin.PostAsync(Connectors, ConnectorOf("erp", EveryScope))).Refusal);
        Assert.Equal(["scopes"], (await Admin.PostAsync(Connectors, ConnectorOf("a", []))).Fields);
        Assert.Equal(["scopes"], (await Admin.PostAsync(Connectors, ConnectorOf("a", ["ReadCosts"]))).Fields);
        Assert.Equal(["sourceSystem"], (await Admin.PostAsync(Connectors, ConnectorOf("Not a name", EveryScope))).Fields);
        Assert.Equal(["facilityIds"], (await Admin.PostAsync(Connectors, ConnectorOf("a", EveryScope, Guid.NewGuid()))).Fields);
        Assert.Equal(
            ["validDays"], (await Admin.PostAsync($"{Connectors}/{Guid.NewGuid()}/key", new { version = 1, validDays = 367 })).Fields);
    }

    [Fact]
    public async Task AConnectionBelongsToItsOrganization()
    {
        var connection = await ConnectAsync();
        var stranger = await StrangerAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"{Connectors}/{connection.Id}")).Status);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await stranger.PostAsync($"{Connectors}/{connection.Id}/revoke", new { version = 1 })).Status);
        await SucceedAsync(FetchAsync(connection, Self));
    }
}
