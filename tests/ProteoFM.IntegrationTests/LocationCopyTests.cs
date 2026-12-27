using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A copy of a location with everything below it.</summary>
public sealed class LocationCopyTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task ACopyHoldsEverythingBelowWithNewCodes()
    {
        var (building, floor, room) = await CreateBuildingAsync();
        await CreateLocationAsync(floor, "Area", "A2", "Store");

        var copy = await CopyAsync(building, Organization.FacilityId, "B2", "Second tower");

        Assert.Equal(HttpStatusCode.Created, copy.Status);
        Assert.Equal(("B2", "Second tower"), (TextOf(copy.Body, "code"), TextOf(copy.Body, "name")));
        var tree = await TreeAsync();
        Assert.Equal(
            [("Building", "B2", "Main site"), ("Floor", "B2-F1", "B2"), ("Area", "B2-A2", "B2-F1"), ("Area", "B2-F1-A1", "B2-F1")],
            BelowOf(tree, copy.Id));

        // The source is as it was.
        Assert.Equal(
            [("Building", "B1", "Main site"), ("Floor", "B1-F1", "B1"), ("Area", "A2", "B1-F1"), ("Area", "B1-F1-A1", "B1-F1")],
            BelowOf(tree, building));
        Assert.Equal("Lobby", (await Admin.ReadAsync($"locations/{room}")).GetProperty("name").GetString());
    }

    [Fact]
    public async Task LabelsAssetsWorkAndHistoryStayWithTheSource()
    {
        var (building, _, room) = await CreateBuildingAsync();
        Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsync($"locations/{building}/labels", new { })).Status);
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            locationId = room,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);

        var copy = await CopyAsync(building, Organization.FacilityId, "B2", "Second tower");

        Assert.Equal(HttpStatusCode.NoContent, (await Admin.GetAsync($"locations/{copy.Id}/labels/current")).Status);
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"assets?locationId={copy.Id}")));
        Assert.Single(ItemsOf(await Admin.ReadAsync($"assets?locationId={building}")));
        Assert.Equal(["location.copied"], await ActionsOfAsync(copy.Id));
        Assert.Equal(["location.label_created", "location.created"], await ActionsOfAsync(building));
        Assert.Equal(3L, await Organization.ExecuteAsync(
            """
            SELECT count(*) FROM platform.audit_events
            WHERE tenant_id = $1 AND (action = 'location.copied' AND subject_id = $2 OR action = 'location.created' AND details ? 'sourceId')
            """,
            Organization.Id, copy.Id));
    }

    [Fact]
    public async Task AnInactivePlaceStaysInactiveInTheCopy()
    {
        var (building, floor, _) = await CreateBuildingAsync();
        await DeactivateAsync(floor);

        var copy = await CopyAsync(building, Organization.FacilityId, "B2", "Second tower");

        var states = (await TreeAsync()).ToDictionary(row => row.GetProperty("code").GetString()!, IsActive);
        Assert.True(copy.Body.GetProperty("isActive").GetBoolean());
        Assert.False(states["B2-F1"]);
        Assert.False(states["B2-F1-A1"]);
    }

    [Fact]
    public async Task ARepeatMakesNoSecondCopy()
    {
        var (building, _, _) = await CreateBuildingAsync();
        var body = new { parentId = Organization.FacilityId, code = "B2", name = "Second tower" };
        var first = await Admin.PostAsync($"locations/{building}/copy", body, "copy-1");
        var repeat = await Admin.PostAsync($"locations/{building}/copy", body, "copy-1");
        var other = await Admin.PostAsync($"locations/{building}/copy", body with { code = "B3" }, "copy-1");

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), repeat.Refusal);
        Assert.Equal("idempotency.mismatch", other.Refusal.Code);
        Assert.Equal(7, (await TreeAsync()).Count);
    }

    [Fact]
    public async Task ARefusedCopyLeavesNothingBehind()
    {
        var (building, floor, room) = await CreateBuildingAsync();
        var closed = await CreateLocationAsync(Organization.FacilityId, "Building", "B9", "Closed");
        await DeactivateAsync(closed);

        var taken = await CopyAsync(building, Organization.FacilityId, "B9", "Second tower");
        var wrong = await CopyAsync(building, room, "B2", "Second tower");
        var inactive = await CopyAsync(floor, closed, "F2", "Second floor");
        var empty = await CopyAsync(building, null, " ", string.Empty);
        var missing = await CopyAsync(building, Guid.NewGuid(), "B2", "Second tower");

        Assert.Equal((HttpStatusCode.Conflict, "location.code_taken"), taken.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "location.parent_kind"), wrong.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "location.inactive"), inactive.Refusal);
        Assert.Equal(["code", "name", "parentId"], empty.Fields.Order());
        Assert.Equal(NotFound, missing.Refusal);
        Assert.Equal(5, (await TreeAsync()).Count);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'location.copied'",
            Organization.Id));
    }

    [Fact]
    public async Task ACopyCanStandBelowItsSourceAndInAnotherSite()
    {
        var (_, floor, room) = await CreateBuildingAsync();
        var other = await Admin.AddFacilityAsync("SITE2");

        var inside = await CopyAsync(room, room, "N1", "Niche");
        var elsewhere = await CopyAsync(floor, other, "B1-F1", "Ground");

        Assert.Equal((HttpStatusCode.Created, room), (inside.Status, inside.Body.GetProperty("parentId").GetGuid()));
        Assert.Equal(other, elsewhere.Body.GetProperty("facilityId").GetGuid());

        // A code is unique in its site only, so nothing has to change in the other one.
        Assert.Equal(
            [("Floor", "B1-F1", "SITE2"), ("Area", "B1-F1-A1", "B1-F1"), ("Area", "B1-F1-N1", "B1-F1-A1")],
            BelowOf(await TreeAsync(), elsewhere.Id));
    }

    [Fact]
    public async Task AWholeSiteIsCopiedByAnAdministratorOfTheOrganizationOnly()
    {
        var (building, _, _) = await CreateBuildingAsync();
        var other = await Admin.AddFacilityAsync("SITE2");
        var site = await SignInAsync("site", Role.FacilityAdmin);
        var technician = await SignInAsync("technician", Role.Technician);

        var copy = await CopyAsync(Organization.FacilityId, null, "SITE3", "Third site");
        var refused = await CopyAsync(Organization.FacilityId, null, "SITE4", "Fourth site", site.Client);
        var foreign = await CopyAsync(building, other, "B2", "Second tower", site.Client);
        var hidden = await CopyAsync(other, null, "SITE4", "Fourth site", site.Client);
        var reader = await CopyAsync(building, Organization.FacilityId, "B2", "Second tower", technician.Client);
        var own = await CopyAsync(building, Organization.FacilityId, "B2", "Second tower", site.Client);

        Assert.Equal(HttpStatusCode.Created, copy.Status);
        Assert.Equal(4, BelowOf(await TreeAsync(), copy.Id).Count);
        Assert.Equal(
            TextOf(await Admin.ReadAsync($"locations/{Organization.FacilityId}"), "timeZone"), TextOf(copy.Body, "timeZone"));
        Assert.Equal(Forbidden, refused.Refusal);
        Assert.Equal(NotFound, foreign.Refusal);
        Assert.Equal(NotFound, hidden.Refusal);
        Assert.Equal(Forbidden, reader.Refusal);
        Assert.Equal(HttpStatusCode.Created, own.Status);
    }

    [Fact]
    public async Task ParallelCopiesGetDifferentCodes()
    {
        var (building, floor, _) = await CreateBuildingAsync();

        var copies = await Task.WhenAll(
            CopyAsync(floor, building, "F2", "Second floor"), CopyAsync(floor, building, "F3", "Third floor"),
            CopyAsync(floor, building, "F2", "Fourth floor"));

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.Conflict],
            copies.Select(copy => copy.Status).Order());
        var codes = (await TreeAsync()).Select(row => row.GetProperty("code").GetString()).ToList();
        Assert.Equal(codes.Distinct(), codes);
    }

    private static bool IsActive(JsonElement row) => row.GetProperty("isActive").GetBoolean();

    /// <summary>Kind and code of a location and of everything below it, with the name or code above, by the order of the codes.</summary>
    private static List<(string Kind, string Code, string Above)> BelowOf(IReadOnlyList<JsonElement> tree, Guid top)
    {
        var rows = tree.ToDictionary(row => row.GetProperty("id").GetGuid());
        var found = new List<(string, string, string)>();
        var level = new List<Guid> { top };
        while (level.Count > 0)
        {
            found.AddRange(level.Select(id => rows[id]).Select(row => (
                TextOf(row, "kind")!, TextOf(row, "code")!, AboveOf(row, rows))).OrderBy(row => row.Item2, StringComparer.Ordinal));
            level = [.. rows.Where(row => ParentOf(row.Value) is { } parent && level.Contains(parent)).Select(row => row.Key)];
        }

        return found;
    }

    private static Guid? ParentOf(JsonElement row) =>
        row.GetProperty("parentId") is { ValueKind: JsonValueKind.String } parent ? parent.GetGuid() : null;

    private static string AboveOf(JsonElement row, Dictionary<Guid, JsonElement> rows)
    {
        if (ParentOf(row) is not { } parent)
        {
            return string.Empty;
        }

        return TextOf(rows[parent], "kind") == "Facility" && TextOf(rows[parent], "name") == "Main site"
            ? "Main site"
            : TextOf(rows[parent], "code")!;
    }

    private async Task<IReadOnlyList<JsonElement>> TreeAsync() =>
        [.. (await Admin.ReadAsync("locations/tree")).EnumerateArray()];

    private async Task<IEnumerable<string?>> ActionsOfAsync(Guid location) =>
        ItemsOf(await Admin.ReadAsync($"locations/{location}/history")).Select(row => TextOf(row, "action"));

    private Task<Answer> CopyAsync(
        Guid source, Guid? parentId, string code, string name, OrganizationClient? person = null) =>
        (person ?? Admin).PostAsync($"locations/{source}/copy", new { parentId, code, name });

    private async Task DeactivateAsync(Guid location)
    {
        var version = (await Admin.ReadAsync($"locations/{location}")).GetProperty("version").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync($"locations/{location}/deactivate", new { version })).Status);
    }

    private async Task<(Guid Building, Guid Floor, Guid Room)> CreateBuildingAsync()
    {
        var building = await CreateLocationAsync(Organization.FacilityId, "Building", "B1", "Tower");
        var floor = await CreateLocationAsync(building, "Floor", "B1-F1", "Ground");
        return (building, floor, await CreateLocationAsync(floor, "Area", "B1-F1-A1", "Lobby"));
    }

    private async Task<Guid> CreateLocationAsync(Guid parentId, string kind, string code, string name)
    {
        var created = await Admin.PostAsync("locations", new { parentId, kind, code, name });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }
}
