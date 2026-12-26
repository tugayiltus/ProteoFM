using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using SkiaSharp;

namespace ProteoFM.IntegrationTests;

/// <summary>Who may open a file, and when: only a member with a session, and only after the scanner has passed it.</summary>
/// <remarks>A worker of another class would try to scan these files, so they do not run at the same time.</remarks>
[Collection(nameof(SendsMail))]
public sealed class FileAccessTests(DatabaseFixture database, StorageFixture storage)
    : IClassFixture<StorageFixture>, IAsyncLifetime
{
    private static readonly (HttpStatusCode, string?) SignInFirst = (HttpStatusCode.Unauthorized, "auth.required");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private BrowserClient browser = null!;
    private OrganizationClient admin = null!;
    private Guid asset;
    private string[] addresses = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys) { Settings = storage.Settings };
        organization = await TestOrganization.CreateAsync(database);
        browser = await api.SignInAsync(organization);
        admin = new OrganizationClient(browser, organization);
        var category = await admin.PostAsync("asset-categories", new { code = "P", name = "Pump" });
        asset = (await admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = organization.FacilityId,
            criticality = "Low",
        })).Id;
        var photo = await admin.PostAsync($"assets/{asset}/files?name=a.jpg", Image("image/jpeg", TestImages.Photo()));
        var logo = await admin.PostAsync(
            "settings/logo?name=logo", Image("image/png", TestImages.Create(4, 4, SKEncodedImageFormat.Png)));
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (photo.Status, logo.Status));
        addresses = [$"files/{photo.Id}/content", $"files/{photo.Id}/thumbnail", "settings/logo"];
    }

    public async ValueTask DisposeAsync()
    {
        browser.Dispose();
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Theory]
    [InlineData("Waiting", HttpStatusCode.Conflict, "file.scan_waiting")]
    [InlineData("Refused", HttpStatusCode.Conflict, "file.scan_refused")]
    [InlineData("Uncheckable", HttpStatusCode.Conflict, "file.scan_uncheckable")]
    [InlineData("Failed", HttpStatusCode.ServiceUnavailable, "file.scan_failed")]
    public async Task NothingIsGivenOutBeforeTheScannerHasPassedIt(string state, HttpStatusCode status, string code)
    {
        await organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = $2, action_due_at = CASE WHEN $2 <> 'Uncheckable' THEN now() END "
            + "WHERE tenant_id = $1", organization.Id, state);

        foreach (var address in addresses)
        {
            Assert.Equal((status, code), (await admin.GetAsync(address)).Refusal);
        }

        var listed = (await admin.ReadAsync($"assets/{asset}/files")).GetProperty("items");
        Assert.Equal(state, Assert.Single(listed.EnumerateArray()).GetProperty("scanState").GetString());
        var settings = await admin.ReadAsync("settings");
        Assert.Equal(JsonValueKind.Null, settings.GetProperty("logoId").ValueKind);
        Assert.Equal(state, settings.GetProperty("logoState").GetString());
        Assert.Equal(JsonValueKind.Null, (await browser.GetJsonAsync("/api/v1/me")).GetProperty("logoId").ValueKind);
    }

    [Fact]
    public async Task ANewFileWaits()
    {
        var listed = (await admin.ReadAsync($"assets/{asset}/files")).GetProperty("items");

        Assert.Equal("Waiting", Assert.Single(listed.EnumerateArray()).GetProperty("scanState").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "file.scan_waiting"), (await admin.GetAsync(addresses[0])).Refusal);
    }

    [Fact]
    public async Task AFileThatIsHiddenDoesNotTellItsState()
    {
        using var stranger = await api.SignInAsync(await TestOrganization.CreateAsync(database));
        using var answer = await stranger.GetAsync($"/api/v1/orgs/{organization.Id}/{addresses[0]}");

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public async Task AnExpiredSessionOpensNoFile()
    {
        await organization.PassFilesAsync();
        await AssertOpenAsync(browser);

        api.Clock.Advance(TimeSpan.FromHours(8) + TimeSpan.FromSeconds(1));

        await AssertClosedAsync(browser);
    }

    [Fact]
    public async Task AWithdrawnMembershipOpensNoFile()
    {
        var email = $"former@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.FacilityAdmin);
        await organization.PassFilesAsync();
        using var former = await api.SignInAsync(organization, email);
        await AssertOpenAsync(former);

        await organization.DeactivateMemberAsync(email);

        await AssertClosedAsync(former);
        await AssertOpenAsync(browser);
    }

    [Theory]
    [InlineData("UPDATE org.files SET scan_state = 'Clean', action_due_at = NULL WHERE tenant_id = $1")]
    [InlineData("INSERT INTO org.files (tenant_id, id, purpose, asset_id, name, content_type, size, created_by, "
        + "created_at, scan_state, action_due_at) SELECT $1, gen_random_uuid(), 'Asset', asset_id, 'F', "
        + "'application/pdf', 1, gen_random_uuid(), now(), 'Clean', NULL FROM org.files WHERE asset_id IS NOT NULL")]
    [InlineData("SELECT * FROM org.file_deletions WHERE tenant_id = $1")]
    public async Task TheApiCannotPassAFileItself(string sql)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var choose = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection, transaction);
        choose.Parameters.AddWithValue(organization.Id.ToString());
        await choose.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(organization.Id);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    private static ByteArrayContent Image(string type, byte[] content) =>
        new(content) { Headers = { ContentType = new MediaTypeHeaderValue(type) } };

    private async Task AssertOpenAsync(BrowserClient person)
    {
        foreach (var address in addresses)
        {
            using var answer = await person.GetAsync($"/api/v1/orgs/{organization.Id}/{address}");
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        }
    }

    private async Task AssertClosedAsync(BrowserClient person)
    {
        var client = new OrganizationClient(person, organization);
        foreach (var address in addresses)
        {
            Assert.Equal(SignInFirst, (await client.GetAsync(address)).Refusal);
        }
    }
}
