using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class LocationTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task TheTreeHoldsFacilitiesBuildingsFloorsAndAreas()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var building = await CreateAsync(browser, organization, "Building", organization.FacilityId, "B1", "Tower");
        var floor = await CreateAsync(browser, organization, "Floor", Id(building), "F1", "Ground");
        var area = await CreateAsync(browser, organization, "Area", Id(floor), "A1", "Lobby");

        var tree = await browser.GetJsonAsync($"{Path(organization)}/tree");
        var read = await browser.GetJsonAsync($"{Path(organization)}/{Id(area)}");
        var found = await browser.GetJsonAsync($"{Path(organization)}?search=LOBB&kind=Area&active=true");

        Assert.Equal(4, tree.GetArrayLength());
        Assert.Equal(organization.FacilityId, building.GetProperty("parentId").GetGuid());
        Assert.Equal(organization.FacilityId, area.GetProperty("facilityId").GetGuid());
        Assert.Equal(
            ["Main site", "Tower", "Ground", "Lobby"],
            read.GetProperty("path").EnumerateArray().Select(step => step.GetProperty("name").GetString()!));
        Assert.Equal(1, found.GetProperty("total").GetInt32());
        Assert.Equal(Id(area), Id(found.GetProperty("items")[0]));
        Assert.Equal(1L, await CountEventsAsync(organization, "location.created", Id(area)));
    }

    [Fact]
    public async Task TheListIsPagedToTheLastRecord()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        await CreateAsync(browser, organization, "Area", organization.FacilityId, "100%", "Same name");
        await CreateAsync(browser, organization, "Area", organization.FacilityId, "1000", "Same name");

        var pages = new List<Guid>();
        foreach (var page in new[] { 1, 2, 3, 4 })
        {
            var read = await browser.GetJsonAsync($"{Path(organization)}?pageSize=1&page={page}");
            Assert.Equal(3, read.GetProperty("total").GetInt32());
            pages.AddRange(read.GetProperty("items").EnumerateArray().Select(Id));
        }

        var literal = await browser.GetJsonAsync($"{Path(organization)}?search=0%25");
        using var tooLarge = await browser.GetAsync($"{Path(organization)}?pageSize=1000");

        Assert.Equal(3, pages.Distinct().Count());
        Assert.Equal(1, literal.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);
    }

    [Fact]
    public async Task ALocationCannotMoveBelowItself()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var outer = await CreateAsync(browser, organization, "Area", organization.FacilityId, "A1", "Outer");
        var inner = await CreateAsync(browser, organization, "Area", Id(outer), "A2", "Inner");

        foreach (var parent in new[] { Id(inner), Id(outer) })
        {
            using var response = await MoveAsync(browser, organization, outer, parent);
            await AssertRejectedAsync(response, HttpStatusCode.Conflict, "location.cycle");
        }
    }

    [Fact]
    public async Task TwoParallelMovesCannotBuildACycle()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var first = await api.SignInAsync(organization);
        using var second = await api.SignInAsync(organization);
        for (var round = 0; round < 5; round++)
        {
            var left = await CreateAsync(first, organization, "Area", organization.FacilityId, $"L{round}", "Left");
            var right = await CreateAsync(first, organization, "Area", organization.FacilityId, $"R{round}", "Right");

            var responses = await Task.WhenAll(
                MoveAsync(first, organization, left, Id(right)), MoveAsync(second, organization, right, Id(left)));

            Assert.Equal(
                [HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(item => item.StatusCode).Order());
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task AParentMustFitExistAndBeInTheSameFacility()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var foreign = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var area = await CreateAsync(browser, organization, "Area", organization.FacilityId, "A1", "Area");
        var other = await CreateAsync(browser, organization, "Facility", null, "SITE2", "Second site", "Europe/Berlin");

        using var wrongKind = await PostAsync(browser, organization, "Building", Id(area), "B1", "Building");
        using var unknown = await PostAsync(browser, organization, "Area", foreign.FacilityId, "A2", "Area");
        using var none = await PostAsync(browser, organization, "Area", null, "A2", "Area");
        using var elsewhere = await MoveAsync(browser, organization, area, Id(other));

        await AssertRejectedAsync(wrongKind, HttpStatusCode.BadRequest, "location.parent_kind");
        await AssertRejectedAsync(unknown, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        await AssertRejectedAsync(elsewhere, HttpStatusCode.BadRequest, "location.facility_fixed");
    }

    [Fact]
    public async Task ACodeIsUniqueInItsFacility()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var other = await CreateAsync(browser, organization, "Facility", null, "SITE2", "Second site", "UTC");
        await CreateAsync(browser, organization, "Area", organization.FacilityId, "A1", "Area");
        await CreateAsync(browser, organization, "Area", Id(other), "A1", "Area");

        using var repeated = await PostAsync(browser, organization, "Area", organization.FacilityId, " A1 ", "Area");

        await AssertRejectedAsync(repeated, HttpStatusCode.Conflict, "location.code_taken");
    }

    [Fact]
    public async Task DeactivationShowsItsImpactAndCoversEverythingBelow()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var building = await CreateAsync(browser, organization, "Building", organization.FacilityId, "B1", "Tower");
        var floor = await CreateAsync(browser, organization, "Floor", Id(building), "F1", "Ground");
        await CreateAsync(browser, organization, "Area", Id(floor), "A1", "Lobby");
        var beside = await CreateAsync(browser, organization, "Area", organization.FacilityId, "A2", "Garden");

        var impact = await browser.GetJsonAsync($"{Path(organization)}/{Id(building)}/deactivation-impact");
        using var stale = await browser.PostAsync(
            $"{Path(organization)}/{Id(building)}/deactivate", new { version = 7 });
        using var off = await browser.PostAsync(
            $"{Path(organization)}/{Id(building)}/deactivate", new { version = 1 });
        var active = await browser.GetJsonAsync($"{Path(organization)}?active=true");
        using var below = await PostAsync(browser, organization, "Area", Id(floor), "A3", "New");
        using var child = await browser.PostAsync($"{Path(organization)}/{Id(floor)}/activate", new { version = 2 });
        using var on = await browser.PostAsync($"{Path(organization)}/{Id(building)}/activate", new { version = 2 });

        Assert.Equal(2, impact.GetProperty("activeLocations").GetInt32());
        await AssertRejectedAsync(stale, HttpStatusCode.Conflict, "version.conflict");
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.Equal(
            new[] { organization.FacilityId, Id(beside) }.Order(),
            active.GetProperty("items").EnumerateArray().Select(Id).Order());
        await AssertRejectedAsync(below, HttpStatusCode.Conflict, "location.inactive");
        await AssertRejectedAsync(child, HttpStatusCode.Conflict, "location.inactive");
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        Assert.Equal(1L, await CountEventsAsync(organization, "location.deactivated", Id(building)));
    }

    [Fact]
    public async Task AFacilityAdministratorWorksInTheOwnFacilityOnly()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        var other = await CreateAsync(admin, organization, "Facility", null, "SITE2", "Second site", "UTC");
        var hidden = await CreateAsync(admin, organization, "Area", Id(other), "A1", "Hidden");
        var email = $"site@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.FacilityAdmin);
        using var browser = await api.SignInAsync(organization, email);

        await CreateAsync(browser, organization, "Area", organization.FacilityId, "A1", "Own");
        var tree = await browser.GetJsonAsync($"{Path(organization)}/tree");
        using var read = await browser.GetAsync($"{Path(organization)}/{Id(hidden)}");
        using var impact = await browser.GetAsync($"{Path(organization)}/{Id(hidden)}/deactivation-impact");
        using var create = await PostAsync(browser, organization, "Area", Id(other), "A2", "Foreign");
        using var change = await MoveAsync(browser, organization, hidden, Id(other));
        using var off = await browser.PostAsync($"{Path(organization)}/{Id(hidden)}/deactivate", new { version = 1 });
        using var facility = await PostAsync(browser, organization, "Facility", null, "SITE3", "Third", "UTC");
        using var close = await browser.PostAsync(
            $"{Path(organization)}/{organization.FacilityId}/deactivate", new { version = 1 });

        Assert.Equal(2, tree.GetArrayLength());
        foreach (var response in new[] { read, impact, create, change, off })
        {
            await AssertRejectedAsync(response, HttpStatusCode.NotFound, "not_found");
        }

        await AssertRejectedAsync(facility, HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertRejectedAsync(close, HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task ATechnicianReadsAndARequesterSeesNothing()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var technician = $"tech@{organization.Slug}.test";
        var requester = $"guest@{organization.Slug}.test";
        await organization.AddMemberAsync(technician, Role.Technician);
        await organization.AddMemberAsync(requester, Role.Requester);
        using var reader = await api.SignInAsync(organization, technician);
        using var guest = await api.SignInAsync(organization, requester);

        using var allowed = await reader.GetAsync(Path(organization));
        using var write = await PostAsync(reader, organization, "Area", organization.FacilityId, "A1", "Area");
        using var refused = await guest.GetAsync($"{Path(organization)}/tree");

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await AssertRejectedAsync(write, HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertRejectedAsync(refused, HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task AStaleChangeIsRefusedAndAFacilityKeepsAValidTimeZone()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var path = $"{Path(organization)}/{organization.FacilityId}";

        using var saved = await browser.PutAsync(
            path, new { code = "HQ", name = "Campus", timeZone = "Europe/Istanbul", version = 1 }, "key-1");
        using var replayed = await browser.PutAsync(
            path, new { code = "HQ", name = "Campus", timeZone = "Europe/Istanbul", version = 1 }, "key-1");
        using var stale = await browser.PutAsync(
            path, new { code = "HQ", name = "Old", timeZone = "UTC", version = 1 });
        using var zone = await browser.PutAsync(
            path, new { code = "HQ", name = "Campus", timeZone = "Mars/Base", version = 2 });

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        await AssertRejectedAsync(replayed, HttpStatusCode.Conflict, "idempotency.replayed");
        await AssertRejectedAsync(stale, HttpStatusCode.Conflict, "version.conflict");
        Assert.Equal(HttpStatusCode.BadRequest, zone.StatusCode);
        Assert.Equal("Campus", (await browser.GetJsonAsync(path)).GetProperty("name").GetString());
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static string Path(TestOrganization organization) => $"/api/v1/orgs/{organization.Id}/locations";

    private static Guid Id(JsonElement location) => location.GetProperty("id").GetGuid();

    private static Task<HttpResponseMessage> PostAsync(
        BrowserClient browser, TestOrganization organization, string kind, Guid? parentId, string code, string name,
        string? timeZone = null) =>
        browser.PostAsync(Path(organization), new { kind, parentId, code, name, timeZone });

    private static async Task<JsonElement> CreateAsync(
        BrowserClient browser, TestOrganization organization, string kind, Guid? parentId, string code, string name,
        string? timeZone = null)
    {
        using var response = await PostAsync(browser, organization, kind, parentId, code, name, timeZone);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static Task<HttpResponseMessage> MoveAsync(
        BrowserClient browser, TestOrganization organization, JsonElement location, Guid parentId) =>
        browser.PutAsync($"{Path(organization)}/{Id(location)}", new
        {
            parentId,
            code = location.GetProperty("code").GetString(),
            name = location.GetProperty("name").GetString(),
            version = location.GetProperty("version").GetInt32(),
        });

    private static async Task AssertRejectedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, await BrowserClient.ReadCodeAsync(response));
    }

    private static async Task<long> CountEventsAsync(TestOrganization organization, string action, Guid subject) =>
        (long)(await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = $2 AND subject_id = $3",
            organization.Id, action, subject))!;
}
