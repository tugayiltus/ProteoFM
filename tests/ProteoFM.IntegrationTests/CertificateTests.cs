using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The certificates of an asset: every version stays, also after its end.</summary>
[Collection(nameof(RunsAlone))]
public sealed class CertificateTests(DatabaseFixture database, StorageFixture storage)
    : FileUpkeepTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Certificates = "certificates";

    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) HasFile = (HttpStatusCode.Conflict, "certificate.has_file");

    private DateOnly Today => DateOnly.FromDateTime(Api.Clock.GetUtcNow().UtcDateTime);

    [Fact]
    public async Task AnOldVersionStaysAfterItsEnd()
    {
        var id = await AddAsync("A-1", Today.AddYears(-1), Today.AddDays(1));
        var file = await UploadAsync(id, 0);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        var renewed = await RenewAsync(id, 1, "A-2", Today.AddDays(2), Today.AddYears(1));
        Assert.Equal(HttpStatusCode.OK, renewed.Status);
        Assert.Equal("Valid", Text(renewed.Body, "state"));

        Api.Clock.Advance(TimeSpan.FromDays(3));
        await SignInAsync();
        var versions = Versions(await Admin.ReadAsync($"{Certificates}/{id}"));

        Assert.Equal(["A-2", "A-1"], versions.Select(row => Text(row, "documentNumber")));
        Assert.Equal(["Valid", "Ended"], versions.Select(row => Text(row, "state")));
        Assert.Equal(file.Id, versions[1].GetProperty("file").GetProperty("id").GetGuid());
        await ScanAllAsync();
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file.Id));
    }

    [Fact]
    public async Task EachAnswerSaysThatItIsNoGuarantee()
    {
        var created = await CreateAsync("A-1", Today, Today.AddDays(5));
        var renewed = await RenewAsync(created.Id, 1, "A-2", Today, Today.AddDays(6));
        var list = Items(await Admin.ReadAsync(Certificates));
        var soon = Items(await Admin.ReadAsync($"{Certificates}/expiring"));

        foreach (var item in new[] { created.Body, renewed.Body, Assert.Single(list), Assert.Single(soon) })
        {
            Assert.Equal("compliance.no_guarantee", Text(item, "notice"));
            Assert.All(Versions(item), row => Assert.Equal("compliance.no_guarantee", Text(row, "notice")));
        }
    }

    [Fact]
    public async Task AVersionCannotBeChangedOrDeleted()
    {
        var id = await AddAsync("A-1", Today, Today.AddDays(5));

        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(id, 0)).Status);
        Assert.Equal(HasFile, (await UploadAsync(id, 0)).Refusal);
        var file = Versions(await Admin.ReadAsync($"{Certificates}/{id}"))[0].GetProperty("file").GetProperty("id").GetGuid();
        Assert.Equal(NotFound, (await Admin.DeleteAsync($"files/{file}")).Refusal);
        foreach (var sql in new[]
        {
            "UPDATE org.certificate_versions SET valid_until = '2099-01-01'", "DELETE FROM org.certificate_versions",
            "DELETE FROM org.certificates",
        })
        {
            await using var connection = new NpgsqlConnection(Database.ApiConnection);
            await connection.OpenAsync(Token);
            await using var command = new NpgsqlCommand(sql, connection);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    [Fact]
    public async Task ARepeatedUploadIsAnsweredAsRepeated()
    {
        var id = await AddAsync("A-1", Today, Today.AddDays(5));
        var key = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(id, 0, key: key)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), (await UploadAsync(id, 0, key: key)).Refusal);
        Assert.Equal(HasFile, (await UploadAsync(id, 0, key: Guid.NewGuid().ToString())).Refusal);
        Assert.Equal(1L, await ReadAsync(
            "SELECT count(*) FROM org.files WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task ARenewalEndsLaterAndIsMadeOnce()
    {
        var id = await AddAsync("A-1", Today, Today.AddDays(5));

        var noLater = await RenewAsync(id, 1, "A-2", Today, Today.AddDays(5));
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), noLater.Refusal);
        Assert.Contains("certificate.ends_no_later", noLater.Body.GetRawText(), StringComparison.Ordinal);
        var backwards = await RenewAsync(id, 1, "A-2", Today.AddDays(9), Today.AddDays(8));
        Assert.Contains("certificate.ends_before_start", backwards.Body.GetRawText(), StringComparison.Ordinal);

        var key = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.OK, (await RenewAsync(id, 1, "A-2", Today, Today.AddDays(6), key)).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"),
            (await RenewAsync(id, 1, "A-2", Today, Today.AddDays(6), key)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await RenewAsync(id, 1, "A-3", Today, Today.AddDays(7))).Refusal);
        Assert.Equal([2, 1], Versions(await Admin.ReadAsync($"{Certificates}/{id}"))
            .Select(row => row.GetProperty("number").GetInt32()));
    }

    [Fact]
    public async Task WhatEndsSoonLooksAtTheNewestVersion()
    {
        var ended = await AddAsync("Ended", Today.AddDays(-9), Today.AddDays(-1));
        var soon = await AddAsync("Soon", Today.AddDays(-9), Today.AddDays(30));
        await AddAsync("Later", Today, Today.AddDays(31));
        var renewed = await AddAsync("Renewed", Today, Today.AddDays(2));
        await RenewAsync(renewed, 1, "Next", Today, Today.AddYears(1));

        var found = Items(await Admin.ReadAsync($"{Certificates}/expiring?days=30"));

        Assert.Equal([ended, soon], found.Select(row => row.GetProperty("id").GetGuid()));
        Assert.Equal(["Ended", "Valid"], found.Select(row => Text(row, "state")));
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync($"{Certificates}/expiring?days=-1")).Status);
    }

    [Fact]
    public async Task AHarmfulFileMakesRoomForAnotherOneAfterItsQuarantine()
    {
        var id = await AddAsync("A-1", Today, Today.AddYears(1));
        var bad = await UploadAsync(id, 0, Harmful);
        await ScanAllAsync();
        Assert.Equal(HttpStatusCode.Conflict, await OpenAsync(bad.Id));

        Api.Clock.Advance(TimeSpan.FromDays(60));
        await CleanUpAsync();
        await SignInAsync();

        var version = Versions(await Admin.ReadAsync($"{Certificates}/{id}"))[0];
        Assert.Equal(JsonValueKind.Null, version.GetProperty("file").ValueKind);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(id, 0)).Status);
    }

    [Fact]
    public async Task OnlyPeopleWhoKeepTheAssetsAddACertificate()
    {
        var id = await AddAsync("A-1", Today, Today.AddDays(5));
        await Admin.AddMemberAsync("tech", Role.Technician);
        await Admin.AddMemberAsync("asker", Role.Requester);
        using var techBrowser = await Api.SignInAsync(Organization, $"tech@{Organization.Slug}.test");
        using var askerBrowser = await Api.SignInAsync(Organization, $"asker@{Organization.Slug}.test");
        var technician = new OrganizationClient(techBrowser, Organization);
        var requester = new OrganizationClient(askerBrowser, Organization);
        (HttpStatusCode, string?) forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal(HttpStatusCode.OK, (await technician.GetAsync($"{Certificates}/{id}")).Status);
        Assert.Equal(forbidden, (await technician.PostAsync(
            $"{Certificates}/{id}/renew", new { version = 1, terms = Terms("A-2", Today, Today.AddDays(9)) })).Refusal);
        Assert.Equal(forbidden, (await requester.GetAsync(Certificates)).Refusal);
    }

    private async Task ScanAllAsync()
    {
        while (await ScanAsync() > 0)
        {
        }
    }

    private static object Terms(string number, DateOnly from, DateOnly until) =>
        new { documentNumber = number, issuer = "Test house", validFrom = from, validUntil = until };

    private static string? Text(JsonElement row, string field) => row.GetProperty(field).GetString();

    private static List<JsonElement> Versions(JsonElement item) => [.. item.GetProperty("versions").EnumerateArray()];

    private static List<JsonElement> Items(JsonElement page) => [.. page.GetProperty("items").EnumerateArray()];

    private async Task<Answer> CreateAsync(string number, DateOnly from, DateOnly until)
    {
        var asset = await ReadAsync("SELECT id FROM org.assets WHERE tenant_id = $1", Organization.Id);
        return await Admin.PostAsync(
            Certificates, new { assetId = asset, name = "Pressure test", terms = Terms(number, from, until) });
    }

    private async Task<Guid> AddAsync(string number, DateOnly from, DateOnly until)
    {
        var created = await CreateAsync(number, from, until);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private Task<Answer> RenewAsync(
        Guid id, int version, string number, DateOnly from, DateOnly until, string? key = null) =>
        Admin.PostAsync($"{Certificates}/{id}/renew", new { version, terms = Terms(number, from, until) }, key);

    private async Task<Answer> UploadAsync(Guid id, int index, string content = Harmless, string? key = null)
    {
        var version = Versions(await Admin.ReadAsync($"{Certificates}/{id}"))[index].GetProperty("id").GetGuid();
        using var body = new ByteArrayContent(Encoding.ASCII.GetBytes(content))
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") },
        };
        return await Admin.PostAsync($"{Certificates}/{id}/versions/{version}/files?name=paper.pdf", body, key);
    }
}
