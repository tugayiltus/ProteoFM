using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;
using SkiaSharp;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(SendsMail))]
public sealed class FileTests(DatabaseFixture database, MailFixture mail, StorageFixture storage)
    : IClassFixture<StorageFixture>, IDisposable
{
    private const string Jpeg = "image/jpeg";
    private const string Png = "image/png";
    private const string Pdf = "application/pdf";
    private const int LargestSize = 20 * 1024 * 1024;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PhotosAndDocumentsBelongToAnAsset()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);

        var photo = await SendAsync(client, asset, "Pump", Jpeg, TestImages.Photo());
        var manual = await SendAsync(client, asset, "Manual ğ.pdf", Pdf, TestImages.Pdf);
        await organization.PassFilesAsync();
        var listed = await client.ReadAsync($"assets/{asset}/files");
        using var downloaded = await browser.GetAsync($"/api/v1/orgs/{organization.Id}/files/{manual.Id}/content");
        var noPreview = await client.GetAsync($"files/{manual.Id}/thumbnail");
        var history = await client.ReadAsync($"assets/{asset}/history");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (photo.Status, manual.Status));
        Assert.Equal("Pump.jpg", photo.Body.GetProperty("name").GetString());
        Assert.Equal(2, listed.GetProperty("total").GetInt32());
        Assert.Equal(
            ["Manual ğ.pdf", "Pump.jpg"],
            listed.GetProperty("items").EnumerateArray().Select(file => file.GetProperty("name").GetString()));
        Assert.Equal(TestImages.Pdf, await downloaded.Content.ReadAsByteArrayAsync(Token));
        Assert.Equal("attachment", downloaded.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("Manual ğ.pdf", downloaded.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.True(downloaded.Headers.CacheControl?.NoStore);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), noPreview.Refusal);
        Assert.Contains(
            "asset.file_added",
            history.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("action").GetString()));
    }

    [Fact]
    public async Task ALocationHasItsOwnFiles()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var west = await client.AddFacilityAsync("WEST");
        var room = (await client.PostAsync("locations", new { parentId = west, kind = "Area", code = "R", name = "Room" })).Id;
        await client.AddMemberAsync("site", Role.FacilityAdmin);
        await client.AddMemberAsync("planner", Role.Planner);
        var planner = await client.MemberAsync($"planner@{organization.Slug}.test");
        await organization.GrantAsync(planner, west, Role.Planner);
        using var siteBrowser = await api.SignInAsync(organization, $"site@{organization.Slug}.test");
        using var plannerBrowser = await api.SignInAsync(organization, $"planner@{organization.Slug}.test");
        var site = new OrganizationClient(siteBrowser, organization);
        var reader = new OrganizationClient(plannerBrowser, organization);
        var notFound = (HttpStatusCode.NotFound, "not_found");
        var forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

        var ofRoom = await client.PostAsync($"locations/{room}/files?name=Rules", ContentOf(Pdf, TestImages.Pdf));
        var ofSite = await client.PostAsync($"locations/{west}/files?name=Site", ContentOf(Jpeg, TestImages.Photo()));
        await organization.PassFilesAsync();

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (ofRoom.Status, ofSite.Status));
        foreach (var (place, file) in new[] { (room, ofRoom.Id), (west, ofSite.Id) })
        {
            var listed = await reader.ReadAsync($"locations/{place}/files");
            Assert.Equal(file, Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal(notFound, (await site.GetAsync($"locations/{place}/files")).Refusal);
            Assert.Equal(
                notFound, (await site.PostAsync($"locations/{place}/files?name=a", ContentOf(Pdf, TestImages.Pdf))).Refusal);
            Assert.Equal(
                forbidden, (await reader.PostAsync($"locations/{place}/files?name=a", ContentOf(Pdf, TestImages.Pdf))).Refusal);
            Assert.Equal(notFound, (await site.GetAsync($"files/{file}/content")).Refusal);
            Assert.Equal(notFound, (await site.DeleteAsync($"files/{file}")).Refusal);
            Assert.Equal(forbidden, (await reader.DeleteAsync($"files/{file}")).Refusal);
        }

        Assert.Equal(TestImages.Pdf, await ReadBytesAsync(plannerBrowser, organization, $"files/{ofRoom.Id}/content"));
        using var removed = await browser.DeleteAsync($"/api/v1/orgs/{organization.Id}/files/{ofRoom.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var actions = (await client.ReadAsync($"locations/{room}/history")).GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("action").GetString());
        Assert.Equal(["location.file_deleted", "location.file_added", "location.created"], actions);
    }

    [Fact]
    public async Task APhotoLosesThePlaceWhereItWasTaken()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);
        var original = TestImages.Photo();
        var photo = await SendAsync(client, asset, "p.jpg", Jpeg, original);
        await organization.PassFilesAsync();

        var kept = await ReadBytesAsync(browser, organization, $"files/{photo.Id}/content");
        var small = await ReadBytesAsync(browser, organization, $"files/{photo.Id}/thumbnail");

        Assert.Contains(TestImages.Secret, Encoding.Latin1.GetString(original), StringComparison.Ordinal);
        Assert.DoesNotContain(TestImages.Secret, Encoding.Latin1.GetString(kept), StringComparison.Ordinal);
        Assert.DoesNotContain(TestImages.Secret, Encoding.Latin1.GetString(small), StringComparison.Ordinal);

        // The note that turned the photo is gone too, so its pixels have to be turned instead.
        Assert.Equal(new SKSizeI(20, 40), TestImages.SizeOf(kept));
        Assert.Equal(new SKSizeI(20, 40), TestImages.SizeOf(small));
    }

    [Fact]
    public async Task ContentHasToFitItsTypeAndTheLimits()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);
        var png = TestImages.Create(4, 4, SKEncodedImageFormat.Png);
        var wrongType = (HttpStatusCode.BadRequest, "file.type");

        Assert.Equal(wrongType, (await SendAsync(client, asset, "a.jpg", Jpeg, png)).Refusal);
        Assert.Equal(wrongType, (await SendAsync(client, asset, "a.png", Png, png[..^30])).Refusal);
        Assert.Equal(wrongType, (await SendAsync(client, asset, "a.png", Png, [])).Refusal);
        Assert.Equal(wrongType, (await SendAsync(client, asset, "a.pdf", Pdf, "<html>"u8.ToArray())).Refusal);
        Assert.Equal(wrongType, (await SendAsync(client, asset, "a.ogg", "audio/ogg", TestImages.Sound)).Refusal);
        Assert.Equal(wrongType, (await SendAsync(client, asset, "a.svg", "image/svg+xml", "<svg/>"u8.ToArray())).Refusal);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "file.dimensions"),
            (await SendAsync(client, asset, "a.png", Png, TestImages.Create(10_000, 5_001, SKEncodedImageFormat.Png)))
            .Refusal);
        Assert.Equal(
            (HttpStatusCode.RequestEntityTooLarge, "file.too_large"),
            (await SendAsync(client, asset, "a.pdf", Pdf, new byte[LargestSize + 1])).Refusal);
        Assert.Equal(["name"], (await SendAsync(client, asset, "../a.png", Png, png)).Fields);
        Assert.Equal(["name"], (await SendAsync(client, asset, "a\u202Egpj.exe", Png, png)).Fields);
        Assert.Equal(["name"], (await SendAsync(client, asset, " ", Png, png)).Fields);
        Assert.Equal(0, (await client.ReadAsync($"assets/{asset}/files")).GetProperty("total").GetInt32());
        Assert.Empty(await storage.ListAsync(organization.Id));
    }

    [Fact]
    public async Task WithoutTheFacilityAFileDoesNotExist()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var west = await client.AddFacilityAsync("WEST");
        var hidden = await CreateAssetAsync(client, west);
        var file = await SendAsync(client, hidden, "a.jpg", Jpeg, TestImages.Photo());
        await organization.PassFilesAsync();
        await client.AddMemberAsync("site", Role.FacilityAdmin);
        await client.AddMemberAsync("tech", Role.Technician);
        using var siteBrowser = await api.SignInAsync(organization, $"site@{organization.Slug}.test");
        using var technicianBrowser = await api.SignInAsync(organization, $"tech@{organization.Slug}.test");
        var site = new OrganizationClient(siteBrowser, organization);
        var technician = new OrganizationClient(technicianBrowser, organization);
        var notFound = (HttpStatusCode.NotFound, "not_found");

        foreach (var person in new[] { site, technician })
        {
            Assert.Equal(notFound, (await person.GetAsync($"assets/{hidden}/files")).Refusal);
            Assert.Equal(notFound, (await person.GetAsync($"files/{file.Id}/content")).Refusal);
            Assert.Equal(notFound, (await person.GetAsync($"files/{file.Id}/thumbnail")).Refusal);
            Assert.Equal(notFound, (await person.DeleteAsync($"files/{file.Id}")).Refusal);
        }

        Assert.Equal(notFound, (await SendAsync(site, hidden, "b.jpg", Jpeg, TestImages.Photo())).Refusal);

        var seen = await CreateAssetAsync(client, organization.FacilityId, "SEEN");
        var visible = await SendAsync(client, seen, "a.jpg", Jpeg, TestImages.Photo());
        var forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal(HttpStatusCode.OK, (await technician.GetAsync($"assets/{seen}/files")).Status);
        Assert.Equal(forbidden, (await technician.DeleteAsync($"files/{visible.Id}")).Refusal);
        Assert.Equal(forbidden, (await SendAsync(technician, seen, "b.jpg", Jpeg, TestImages.Photo())).Refusal);
    }

    [Fact]
    public async Task TheWorkerDeletesTheContentOfADeletedFile()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);
        var file = await SendAsync(client, asset, "a.jpg", Jpeg, TestImages.Photo());
        var before = await storage.ListAsync(organization.Id);

        var deleted = await client.DeleteAsync($"files/{file.Id}");
        var gone = await client.GetAsync($"files/{file.Id}/content");
        using var worker = await StartWorkerAsync();
        await WaitForObjectsAsync(organization.Id, 0);
        await worker.StopAsync(Token);

        Assert.Equal(
            [$"{organization.Id}/{file.Id}", $"{organization.Id}/{file.Id}-thumbnail"], before.Order());
        Assert.Equal(HttpStatusCode.NoContent, deleted.Status);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), gone.Refusal);
    }

    [Fact]
    public async Task WithoutTheStoreNothingIsKept()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var asset = await CreateAssetAsync(client, organization.FacilityId);

        var refused = await SendAsync(client, asset, "a.pdf", Pdf, TestImages.Pdf);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "storage.unavailable"), refused.Refusal);
        Assert.Equal(0, (await client.ReadAsync($"assets/{asset}/files")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task TheLogoStaysInItsOrganization()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        using var otherBrowser = await api.SignInAsync(other);
        var client = new OrganizationClient(browser, organization);
        var foreign = new OrganizationClient(otherBrowser, other);
        await client.AddMemberAsync("requester", Role.Requester);
        using var requesterBrowser = await api.SignInAsync(organization, $"requester@{organization.Slug}.test");
        var requester = new OrganizationClient(requesterBrowser, organization);
        var notFound = (HttpStatusCode.NotFound, "not_found");
        Assert.Equal(notFound, (await client.GetAsync("settings/logo")).Refusal);

        var first = await SendLogoAsync(client, Png, TestImages.Create(600, 300, SKEncodedImageFormat.Png));
        var second = await SendLogoAsync(client, Png, TestImages.Create(1000, 100, SKEncodedImageFormat.Png));
        await organization.PassFilesAsync();
        var settings = await requester.ReadAsync("settings");
        var account = await requesterBrowser.GetJsonAsync("/api/v1/me");
        var logo = await ReadBytesAsync(requesterBrowser, organization, "settings/logo");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.Status, second.Status));
        Assert.Equal(second.Id, settings.GetProperty("logoId").GetGuid());
        Assert.Equal(second.Id, account.GetProperty("logoId").GetGuid());
        Assert.Equal(new SKSizeI(480, 48), TestImages.SizeOf(logo));
        Assert.Equal(notFound, (await foreign.GetAsync("settings/logo")).Refusal);
        Assert.Equal(notFound, (await foreign.GetAsync($"files/{second.Id}/content")).Refusal);
        Assert.Equal(notFound, (await foreign.DeleteAsync($"files/{second.Id}")).Refusal);
        using var direct = await otherBrowser.GetAsync($"/api/v1/orgs/{organization.Id}/settings/logo");
        Assert.False(direct.IsSuccessStatusCode);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await SendLogoAsync(requester, Png, TestImages.Create(4, 4, SKEncodedImageFormat.Png))).Refusal);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"), (await requester.DeleteAsync($"files/{second.Id}")).Refusal);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "file.type"), (await SendLogoAsync(client, Pdf, TestImages.Pdf)).Refusal);

        using (var worker = await StartWorkerAsync())
        {
            await WaitForObjectsAsync(organization.Id, 2);
            await worker.StopAsync(Token);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"files/{second.Id}")).Status);
        Assert.Equal(notFound, (await client.GetAsync("settings/logo")).Refusal);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task<Guid> CreateAssetAsync(OrganizationClient client, Guid facilityId, string code = "P-1")
    {
        var category = await client.PostAsync("asset-categories", new { code, name = code });
        var asset = await client.PostAsync(
            "assets", new { code, name = code, categoryId = category.Id, facilityId, criticality = "Low" });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }

    private static Task<Answer> SendAsync(
        OrganizationClient client, Guid asset, string name, string type, byte[] content) =>
        client.PostAsync($"assets/{asset}/files?name={Uri.EscapeDataString(name)}", ContentOf(type, content));

    private static Task<Answer> SendLogoAsync(OrganizationClient client, string type, byte[] content) =>
        client.PostAsync("settings/logo?name=logo", ContentOf(type, content));

    private static ByteArrayContent ContentOf(string type, byte[] content) =>
        new(content) { Headers = { ContentType = new MediaTypeHeaderValue(type) } };

    private static async Task<byte[]> ReadBytesAsync(BrowserClient browser, TestOrganization organization, string path)
    {
        using var response = await browser.GetAsync($"/api/v1/orgs/{organization.Id}/{path}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(Token);
    }

    private ApiHost CreateApi() => new(database, keys) { Settings = storage.Settings };

    private async Task<IHost> StartWorkerAsync()
    {
        var settings = database.WorkerSettings.Concat(mail.Settings).Concat(storage.Settings)
            .Append(new("DataProtection:KeysPath", keys));
        var worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        return worker;
    }

    private async Task WaitForObjectsAsync(Guid tenantId, int count)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(Patience);
        while ((await storage.ListAsync(tenantId)).Count != count)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
        }
    }
}
