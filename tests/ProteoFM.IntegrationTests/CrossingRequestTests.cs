using System.Net;
using System.Net.Http.Headers;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A person of one organization tries the identifiers and codes of another one.</summary>
public sealed class CrossingRequestTests(DatabaseFixture database, StorageFixture storage)
    : IClassFixture<StorageFixture>, IAsyncLifetime
{
    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private ApiHost api = null!;
    private TestOrganization owner = null!;
    private TestOrganization stranger = null!;
    private BrowserClient ownerBrowser = null!;
    private OrganizationClient ownerClient = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys) { Settings = storage.Settings };
        owner = await TestOrganization.CreateAsync(database);
        stranger = await TestOrganization.CreateAsync(database);
        ownerBrowser = await api.SignInAsync(owner);
        ownerClient = new OrganizationClient(ownerBrowser, owner);
    }

    public async ValueTask DisposeAsync()
    {
        ownerBrowser.Dispose();
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task FilesAndLabelsOfAnotherOrganizationDoNotExist(Role role)
    {
        var asset = await CreateAssetAsync();
        var file = await UploadAsync(ownerClient, asset);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        var label = await ownerClient.PostAsync($"assets/{asset}/labels", new { });
        Assert.Equal(HttpStatusCode.Created, label.Status);
        var code = label.Body.GetProperty("code").GetString()!;
        using var browser = await SignInStrangerAsync(role);

        // Once inside the own organization, and once with the address of the other one.
        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            Answer[] answers =
            [
                await client.GetAsync($"assets/{asset}"),
                await client.GetAsync($"assets/{asset}/files"),
                await client.GetAsync($"files/{file.Id}/content"),
                await client.GetAsync($"files/{file.Id}/thumbnail"),
                await client.DeleteAsync($"files/{file.Id}"),
                await UploadAsync(client, asset),
                await client.GetAsync($"assets/{asset}/labels/current"),
                await client.GetAsync($"assets/{asset}/labels/current/svg"),
                await client.PostAsync($"assets/{asset}/labels", new { }),
                await client.PostAsync($"labels/{label.Id}/revoke", new { }),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        Assert.Equal(NotFound, (await ResolveAsync(browser, code)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(ownerBrowser, code)).Status);
        using var content = await ownerBrowser.GetAsync($"/api/v1/orgs/{owner.Id}/files/{file.Id}/content");
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Requester)]
    public async Task NobodyDecidesAboutTheNewMembersOfAnotherOrganization(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var link = (Guid)(await owner.ExecuteAsync(
            "SELECT id FROM identity.join_links WHERE tenant_id = $1", owner.Id))!;
        var request = (Guid)(await owner.ExecuteAsync(
            "UPDATE identity.join_requests SET status = 'Pending' WHERE tenant_id = $1 RETURNING id", owner.Id))!;
        using var browser = await SignInStrangerAsync(role);

        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            Answer[] answers =
            [
                await client.PostAsync($"join-links/{link}/revoke", new { version = 1 }),
                await client.PostAsync($"join-requests/{request}/approve", new { version = 1 }),
                await client.PostAsync($"join-requests/{request}/reject", new { version = 1 }),
                await client.PostAsync(
                    "join-links",
                    new { facilityId = owner.FacilityId, role = nameof(Role.Requester), validDays = 7, maxUses = 1 }),
            ];

            // The site in a body is a wrong value and not a wrong address, so its answer has a form of its own.
            Assert.All(answers[..^1], answer => AssertRefused(role, answer));
            Assert.InRange((int)answers[^1].Status, 400, 499);
        }

        Assert.Equal(1L, await owner.ExecuteAsync(
            "SELECT count(*) FROM identity.join_requests WHERE tenant_id = $1 AND status = 'Pending'", owner.Id));
        Assert.Equal(1L, await owner.ExecuteAsync(
            "SELECT count(*) FROM identity.join_links WHERE tenant_id = $1 AND version = 1", owner.Id));
        Assert.Equal(0L, await stranger.ExecuteAsync(
            "SELECT count(*) FROM identity.join_links WHERE tenant_id = $1", stranger.Id));
    }

    [Fact]
    public async Task ThePasswordOpensOnlyTheOwnOrganization()
    {
        using var browser = api.CreateBrowser();

        using var crossing = await browser.SignInAsync(stranger.Slug, owner.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, crossing.StatusCode);
        Assert.Equal("auth.invalid_credentials", await BrowserClient.ReadCodeAsync(crossing));
        Assert.Equal(0L, await stranger.ExecuteAsync(
            "SELECT count(*) FROM identity.sessions WHERE tenant_id = $1", stranger.Id));

        using var right = await browser.SignInAsync(owner.Slug, owner.AdminEmail, TestOrganization.Password);
        Assert.True(right.IsSuccessStatusCode);
        using var switching = await browser.PostAsync("/api/v1/auth/organization", new { organizationId = stranger.Id });
        Assert.Equal(HttpStatusCode.NotFound, switching.StatusCode);
    }

    /// <summary>A role without the right hears that. Whoever has the right hears that the record does not exist.</summary>
    private static void AssertRefused(Role role, Answer answer)
    {
        if (role == Role.OrgAdmin)
        {
            Assert.Equal(NotFound, answer.Refusal);
        }
        else
        {
            Assert.Contains(answer.Refusal, new[] { NotFound, Forbidden });
        }
    }

    private async Task<BrowserClient> SignInStrangerAsync(Role role)
    {
        var email = $"crossing@{stranger.Slug}.test";
        await stranger.AddMemberAsync(email, role);
        return await api.SignInAsync(stranger, email);
    }

    private async Task<Guid> CreateAssetAsync()
    {
        var category = await ownerClient.PostAsync("asset-categories", new { code = "PUMP", name = "Pump" });
        var asset = await ownerClient.PostAsync(
            "assets",
            new { code = "P-1", name = "P-1", categoryId = category.Id, facilityId = owner.FacilityId, criticality = "Low" });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }

    private static Task<Answer> UploadAsync(OrganizationClient client, Guid asset) => client.PostAsync(
        $"assets/{asset}/files?name=plate.jpg",
        new ByteArrayContent(TestImages.Photo()) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } });

    private static Task<Answer> ResolveAsync(BrowserClient browser, string code) =>
        OrganizationClient.AnswerAsync(browser.GetAsync($"/api/v1/labels/{Uri.EscapeDataString(code)}"));
}
