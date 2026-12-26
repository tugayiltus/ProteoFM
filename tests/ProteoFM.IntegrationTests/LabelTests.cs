using System.Net;
using System.Xml.Linq;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class LabelTests(DatabaseFixture database) : IDisposable
{
    private const string PublicUrl = "https://fm.example.test/";
    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string?) Revoked = (HttpStatusCode.Conflict, "label.revoked");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACodeLeadsToItsAsset()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);

        using var before = await browser.GetAsync($"/api/v1/orgs/{organization.Id}/assets/{asset}/labels/current");
        var label = await client.PostAsync($"assets/{asset}/labels", new { });
        var code = CodeOf(label);
        var current = await client.ReadAsync($"assets/{asset}/labels/current");
        var history = await client.ReadAsync($"assets/{asset}/history");

        Assert.Equal(HttpStatusCode.NoContent, before.StatusCode);
        Assert.Equal(HttpStatusCode.Created, label.Status);
        Assert.Matches("^[2-9A-HJ-NP-Z]{10}$", code);
        Assert.Equal(code, current.GetProperty("code").GetString());
        Assert.Contains(
            "asset.label_created",
            history.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("action").GetString()));

        // People type the code as they read it from the label.
        foreach (var typed in new[] { code, code.ToLowerInvariant(), $"{code[..5]}-{code[5..]}", $" {code[..5]} {code[5..]} " })
        {
            var target = await ResolveAsync(browser, typed);
            Assert.Equal(HttpStatusCode.OK, target.Status);
            Assert.Equal(asset, target.Body.GetProperty("assetId").GetGuid());
        }

        Assert.Equal(NotFound, (await ResolveAsync(browser, "2222222222")).Refusal);
        Assert.Equal(NotFound, (await ResolveAsync(browser, "nonsense")).Refusal);
    }

    [Fact]
    public async Task ANewLabelRevokesTheOldOne()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);

        var first = await client.PostAsync($"assets/{asset}/labels", new { });
        var second = await client.PostAsync($"assets/{asset}/labels", new { });

        Assert.Equal(Revoked, (await ResolveAsync(browser, CodeOf(first))).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(browser, CodeOf(second))).Status);

        var revoked = await client.PostAsync($"labels/{second.Id}/revoke", new { });
        var again = await client.PostAsync($"labels/{second.Id}/revoke", new { });
        using var current = await browser.GetAsync($"/api/v1/orgs/{organization.Id}/assets/{asset}/labels/current");

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (revoked.Status, again.Status));
        Assert.Equal(revoked.Body.GetProperty("revokedAt").GetString(), again.Body.GetProperty("revokedAt").GetString());
        Assert.Equal(Revoked, (await ResolveAsync(browser, CodeOf(second))).Refusal);
        Assert.Equal(HttpStatusCode.NoContent, current.StatusCode);
        Assert.Equal(NotFound, (await client.GetAsync($"assets/{asset}/labels/current/svg")).Refusal);
        Assert.Equal(2L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'asset.label_revoked'",
            organization.Id));
    }

    [Fact]
    public async Task LabelsAtTheSameTimeLeaveOneValid()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);

        var labels = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => client.PostAsync($"assets/{asset}/labels", new { })));

        Assert.All(labels, label => Assert.Equal(HttpStatusCode.Created, label.Status));
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM org.asset_labels WHERE tenant_id = $1 AND revoked_at IS NULL", organization.Id));
    }

    [Fact]
    public async Task ACodeGivesNoRight()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var hidden = await CreateAssetAsync(client, await client.AddFacilityAsync("WEST"));
        var old = CodeOf(await client.PostAsync($"assets/{hidden}/labels", new { }));
        var valid = await client.PostAsync($"assets/{hidden}/labels", new { });
        await client.AddMemberAsync("site", Role.FacilityAdmin);
        await client.AddMemberAsync("tech", Role.Technician);
        await client.AddMemberAsync("requester", Role.Requester);
        using var siteBrowser = await api.SignInAsync(organization, $"site@{organization.Slug}.test");
        using var technicianBrowser = await api.SignInAsync(organization, $"tech@{organization.Slug}.test");
        using var requesterBrowser = await api.SignInAsync(organization, $"requester@{organization.Slug}.test");
        var stranger = await TestOrganization.CreateAsync(database);
        using var strangerBrowser = await api.SignInAsync(stranger);
        using var nobody = api.CreateBrowser();
        var site = new OrganizationClient(siteBrowser, organization);
        var technician = new OrganizationClient(technicianBrowser, organization);

        // Whether a label was revoked is a fact about an asset that these people do not see.
        foreach (var person in new[] { siteBrowser, technicianBrowser, requesterBrowser, strangerBrowser })
        {
            Assert.Equal(NotFound, (await ResolveAsync(person, old)).Refusal);
            Assert.Equal(NotFound, (await ResolveAsync(person, CodeOf(valid))).Refusal);
        }

        Assert.Equal(NotFound, (await ResolveAsync(requesterBrowser, "2222222222")).Refusal);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ResolveAsync(nobody, CodeOf(valid))).Status);
        Assert.Equal(NotFound, (await site.PostAsync($"assets/{hidden}/labels", new { })).Refusal);
        Assert.Equal(NotFound, (await site.PostAsync($"labels/{valid.Id}/revoke", new { })).Refusal);
        Assert.Equal(NotFound, (await site.GetAsync($"assets/{hidden}/labels/current")).Refusal);
        Assert.Equal(NotFound, (await site.GetAsync($"assets/{hidden}/labels/current/svg")).Refusal);

        var seen = await CreateAssetAsync(client, organization.FacilityId, "SEEN");
        var label = await client.PostAsync($"assets/{seen}/labels", new { });
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(technicianBrowser, CodeOf(label))).Status);

        // People who ask for work may name the asset, but still not open it.
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(requesterBrowser, CodeOf(label))).Status);
        var requester = new OrganizationClient(requesterBrowser, organization);
        Assert.Equal(Forbidden, (await requester.GetAsync($"assets/{seen}")).Refusal);
        Assert.Equal(Forbidden, (await requester.GetAsync($"assets/{seen}/labels/current")).Refusal);
        Assert.Equal(Forbidden, (await technician.PostAsync($"assets/{seen}/labels", new { })).Refusal);
        Assert.Equal(Forbidden, (await technician.PostAsync($"labels/{label.Id}/revoke", new { })).Refusal);
    }

    [Fact]
    public async Task ThePrintedLabelHoldsTheAddressAndNoScript()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        const string AssetCode = "<script>&\"P-1";
        var asset = await CreateAssetAsync(client, organization.FacilityId, AssetCode);
        var code = CodeOf(await client.PostAsync($"assets/{asset}/labels", new { }));

        using var answer = await browser.GetAsync($"/api/v1/orgs/{organization.Id}/assets/{asset}/labels/current/svg");
        var text = await answer.Content.ReadAsStringAsync(Token);
        var image = XDocument.Parse(text);

        Assert.Equal("image/svg+xml", answer.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", answer.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(["nosniff"], answer.Headers.GetValues("X-Content-Type-Options"));
        Assert.True(answer.Headers.CacheControl?.NoStore);
        Assert.Contains(image.Descendants(), node => node.Name.LocalName == "desc" && node.Value == $"{PublicUrl}q/{code}");
        Assert.Contains(image.Descendants(), node => node.Name.LocalName == "text" && node.Value == AssetCode);
        Assert.Contains(image.Descendants(), node => node.Name.LocalName == "text" && node.Value == $"{code[..5]} {code[5..]}");
        Assert.DoesNotContain(image.Descendants(), node => node.Name.LocalName is "script" or "foreignObject" or "a" or "image");
        Assert.DoesNotContain(
            image.Descendants().Attributes(),
            attribute => attribute.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase)
                || attribute.Name.LocalName == "href");
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static string CodeOf(Answer label) => label.Body.GetProperty("code").GetString()!;

    private static Task<Answer> ResolveAsync(BrowserClient browser, string code) =>
        OrganizationClient.AnswerAsync(browser.GetAsync($"/api/v1/labels/{Uri.EscapeDataString(code)}"));

    private static async Task<Guid> CreateAssetAsync(OrganizationClient client, Guid facilityId, string code = "P-1")
    {
        var category = await client.PostAsync("asset-categories", new { code, name = code });
        var asset = await client.PostAsync(
            "assets", new { code, name = code, categoryId = category.Id, facilityId, criticality = "Low" });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }

    private ApiHost CreateApi() => new(database, keys);
}
