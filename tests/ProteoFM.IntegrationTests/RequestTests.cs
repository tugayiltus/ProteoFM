using System.Net;
using System.Net.Http.Headers;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class RequestTests(DatabaseFixture database, StorageFixture storage)
    : IClassFixture<StorageFixture>, IAsyncLifetime
{
    private const string Jpeg = "image/jpeg";
    private const int MostPhotos = 10;
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");
    private static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private BrowserClient requesterBrowser = null!;
    private OrganizationClient requester = null!;
    private Guid category;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys) { Settings = storage.Settings };
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        (requesterBrowser, requester) = await SignInAsync("requester", Role.Requester);
        category = (await admin.PostAsync("request-categories", new { name = "Heating", priority = "High" })).Id;
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task ARequestWaitsWithANumberAndTellsOnlyWhatThePortalMayShow()
    {
        var room = await AddRoomAsync(organization.FacilityId, "R-1");
        var asset = await AddAssetAsync(organization.FacilityId, "P-1", room);

        var created = await SendAsync(asset: asset);
        await organization.ExecuteAsync(
            "UPDATE org.work_orders SET internal_note = 'secret' WHERE id = $1", created.Id);
        var body = await requester.ReadAsync($"requests/mine/{created.Id}");
        var listed = await requester.ReadAsync("requests/mine");

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal(
            [
                "id", "number", "status", "title", "description", "categoryName", "place", "asset", "message", "createdAt",
                "decidedAt", "files", "form", "canChange", "version",
            ],
            body.EnumerateObject().Select(field => field.Name));
        Assert.Matches("^20[0-9]{2}-00001$", body.GetProperty("number").GetString());
        Assert.Equal("Waiting", body.GetProperty("status").GetString());
        Assert.Equal("R-1", body.GetProperty("place").EnumerateArray().Last().GetString());
        Assert.Equal("P-1", body.GetProperty("asset").GetProperty("code").GetString());
        Assert.True(body.GetProperty("canChange").GetBoolean());
        Assert.DoesNotContain("secret", body.GetRawText() + listed.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(
            "High/service_request",
            await organization.ExecuteAsync(
                "SELECT w.priority || '/' || t.key FROM org.work_orders w JOIN org.work_types t ON t.id = w.work_type_id "
                + "WHERE w.id = $1", created.Id));
    }

    [Fact]
    public async Task ARequestNeedsATargetThatFits()
    {
        var other = await admin.AddFacilityAsync("OTHER");
        var foreignRoom = await AddRoomAsync(other, "R-2");
        var foreignAsset = await AddAssetAsync(other, "P-2", null);
        var idle = await AddAssetAsync(organization.FacilityId, "P-3", null);
        await organization.ExecuteAsync("UPDATE org.assets SET is_active = false WHERE id = $1", idle);
        var closed = await admin.PostAsync("request-categories", new { name = "Old", priority = "Low" });
        await admin.PostAsync($"request-categories/{closed.Id}/deactivate", new { version = closed.Version });

        await AssertWrongAsync("locationId", SendAsync(location: foreignRoom));
        await AssertWrongAsync("assetId", SendAsync(asset: foreignAsset));
        await AssertWrongAsync("assetId", SendAsync(asset: idle));
        await AssertWrongAsync("categoryId", SendAsync(categoryId: closed.Id));
        var forbidden = await SendAsync(facility: other);
        var empty = await SendAsync(title: " ", description: new string('x', 4001));

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), forbidden.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), empty.Refusal);
        Assert.Equal(["description", "title"], empty.Fields.Order());
        Assert.Equal(0, (await requester.ReadAsync("requests/mine")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task TheSameKeySendsOneRequest()
    {
        var first = await SendAsync(key: "key-1");
        var second = await SendAsync(key: "key-1");

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), second.Refusal);
        Assert.Equal(1, (await requester.ReadAsync("requests/mine")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task NobodyElseReachesARequestThroughThePortal()
    {
        var created = await SendAsync();
        var photo = await AddPhotoAsync(requester, created.Id);
        await organization.PassFilesAsync();
        var (_, stranger) = await SignInAsync("stranger", Role.Requester);

        Assert.Equal(HttpStatusCode.Created, photo.Status);
        foreach (var person in new[] { stranger, admin })
        {
            Assert.Equal(NotFound, (await person.GetAsync($"requests/mine/{created.Id}")).Refusal);
            Assert.Equal(NotFound, (await CancelAsync(person, created)).Refusal);
            Assert.Equal(NotFound, (await AddPhotoAsync(person, created.Id)).Refusal);
        }

        Assert.Equal(NotFound, (await stranger.GetAsync($"files/{photo.Id}/content")).Refusal);
        Assert.Equal(NotFound, (await admin.DeleteAsync($"files/{photo.Id}")).Refusal);
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(requesterBrowser, $"files/{photo.Id}/content"));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(requesterBrowser, $"files/{photo.Id}/thumbnail"));
    }

    [Fact]
    public async Task ThePhotoIsOpenToThePlannerOfTheFacilityOnly()
    {
        var other = await admin.AddFacilityAsync("OTHER");
        var created = await SendAsync();
        var photo = await AddPhotoAsync(requester, created.Id);
        await organization.PassFilesAsync();
        var (near, _) = await SignInAsync("near", Role.Planner);
        var (far, _) = await SignInAsync("far", Role.Planner);
        await organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE tenant_id = $1 AND membership_id = "
            + "(SELECT m.id FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
            + "WHERE m.tenant_id = $1 AND u.email LIKE 'far@%')", organization.Id, other);

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(near, $"files/{photo.Id}/content"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(far, $"files/{photo.Id}/content"));
    }

    [Fact]
    public async Task ThePhotoIsOpenToWhoeverHasTheWork()
    {
        var created = await SendAsync();
        var photo = await AddPhotoAsync(requester, created.Id);
        await organization.PassFilesAsync();
        var (worker, _) = await SignInAsync("worker", Role.Technician);
        var (colleague, _) = await SignInAsync("colleague", Role.Technician);
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(worker, $"files/{photo.Id}/content"));

        await organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Assigned', assignee_id = $2 WHERE tenant_id = $1 AND id = $3",
            organization.Id, await admin.MemberAsync($"worker@{organization.Slug}.test"), created.Id);

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(worker, $"files/{photo.Id}/content"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(colleague, $"files/{photo.Id}/content"));
    }

    [Fact]
    public async Task ARequestTakesTenPhotosAndNoDocuments()
    {
        var created = await SendAsync();
        for (var count = 1; count < MostPhotos; count++)
        {
            Assert.Equal(HttpStatusCode.Created, (await AddPhotoAsync(requester, created.Id)).Status);
        }

        // Two processes, because one decodes only one image of an organization at a time.
        await using var second = new ApiHost(database, keys) { Settings = storage.Settings };
        using var browser = await second.SignInAsync(organization, $"requester@{organization.Slug}.test");
        var last = await Task.WhenAll(
            AddPhotoAsync(requester, created.Id),
            AddPhotoAsync(new OrganizationClient(browser, organization), created.Id));
        var document = await requester.PostAsync(
            $"requests/mine/{created.Id}/files?name=a.pdf", ContentOf("application/pdf", TestImages.Pdf));

        Assert.Single(last, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(
            (HttpStatusCode.Conflict, "request.too_many_photos"),
            Assert.Single(last, answer => answer.Status != HttpStatusCode.Created).Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "file.type"), document.Refusal);
        Assert.Equal(
            MostPhotos, (await requester.ReadAsync($"requests/mine/{created.Id}")).GetProperty("files").GetArrayLength());
    }

    [Fact]
    public async Task ARequestCanBeTakenBackUntilSomebodyDecides()
    {
        var waiting = await SendAsync();
        var decided = await SendAsync();
        await organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Open', version = 2 WHERE id = $1", decided.Id);

        var old = await requester.PostAsync($"requests/mine/{waiting.Id}/cancel", new { version = 7 });
        var cancelled = await CancelAsync(requester, waiting);

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), old.Refusal);
        Assert.Equal("Cancelled", cancelled.Body.GetProperty("status").GetString());
        Assert.False(cancelled.Body.GetProperty("canChange").GetBoolean());
        Assert.Equal(WrongStatus, (await CancelAsync(requester, waiting)).Refusal);
        Assert.Equal(WrongStatus, (await CancelAsync(requester, decided)).Refusal);
        Assert.Equal(WrongStatus, (await AddPhotoAsync(requester, decided.Id)).Refusal);
        Assert.Equal(
            "Accepted",
            (await requester.ReadAsync($"requests/mine/{decided.Id}")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task TheFormOffersPlacesAndAssetsOfTheOwnFacilitiesOnly()
    {
        var other = await admin.AddFacilityAsync("OTHER");
        await AddRoomAsync(other, "R-2");
        var room = await AddRoomAsync(organization.FacilityId, "R-1");
        var asset = await AddAssetAsync(organization.FacilityId, "P-1", room);
        var foreign = await AddAssetAsync(other, "P-2", null);

        var places = await requester.ReadAsync("requests/locations");
        var known = await requester.ReadAsync($"requests/assets/{asset}");

        Assert.Equal(
            new[] { organization.FacilityId, room }.Order(),
            places.GetProperty("items").EnumerateArray().Select(place => place.GetProperty("id").GetGuid()).Order());
        Assert.Equal(["id", "code", "name", "facilityId", "locationId", "path"],
            known.EnumerateObject().Select(field => field.Name));
        Assert.Equal(room, known.GetProperty("locationId").GetGuid());
        Assert.Equal(NotFound, (await requester.GetAsync($"requests/assets/{foreign}")).Refusal);
        await organization.ExecuteAsync("UPDATE org.assets SET is_active = false WHERE id = $1", asset);
        Assert.Equal(NotFound, (await requester.GetAsync($"requests/assets/{asset}")).Refusal);
    }

    private static async Task AssertWrongAsync(string field, Task<Answer> request)
    {
        var answer = await request;
        Assert.Equal(WrongTarget, answer.Refusal);
        Assert.Equal([field], answer.Fields);
    }

    private static Task<Answer> CancelAsync(OrganizationClient person, Answer request) =>
        person.PostAsync($"requests/mine/{request.Id}/cancel", new { version = 1 });

    private static Task<Answer> AddPhotoAsync(OrganizationClient person, Guid request) =>
        person.PostAsync($"requests/mine/{request}/files?name=photo", ContentOf(Jpeg, TestImages.Photo()));

    private static ByteArrayContent ContentOf(string type, byte[] content) =>
        new(content) { Headers = { ContentType = new MediaTypeHeaderValue(type) } };

    private async Task<HttpStatusCode> StatusOfAsync(BrowserClient person, string path)
    {
        using var response = await person.GetAsync($"/api/v1/orgs/{organization.Id}/{path}");
        return response.StatusCode;
    }

    private async Task<(BrowserClient Browser, OrganizationClient Client)> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        var browser = await api.SignInAsync(organization, email);
        return (browser, new OrganizationClient(browser, organization));
    }

    private Task<Answer> SendAsync(
        Guid? facility = null, Guid? location = null, Guid? asset = null, Guid? categoryId = null,
        string title = "No heat", string description = "The radiator stays cold.", string? key = null) =>
        requester.PostAsync(
            "requests",
            new
            {
                facilityId = facility ?? organization.FacilityId,
                locationId = location,
                assetId = asset,
                categoryId = categoryId ?? category,
                title,
                description,
            },
            key);

    private async Task<Guid> AddRoomAsync(Guid facilityId, string code)
    {
        var room = await admin.PostAsync("locations", new { kind = "Area", code, name = code, parentId = facilityId });
        Assert.Equal(HttpStatusCode.Created, room.Status);
        return room.Id;
    }

    private async Task<Guid> AddAssetAsync(Guid facilityId, string code, Guid? locationId)
    {
        var kind = await admin.PostAsync("asset-categories", new { code, name = code });
        var asset = await admin.PostAsync(
            "assets",
            new { code, name = code, categoryId = kind.Id, facilityId, locationId, criticality = "Low" });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }
}
