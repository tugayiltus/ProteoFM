using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class SavedFilterTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private const string Path = "saved-filters";
    private const int MostFilters = 50;

    [Fact]
    public async Task AFilterIsKeptChangedAndTakenAway()
    {
        var created = await Admin.PostAsync(Path, new
        {
            name = " Late pumps ",
            filter = new { search = "pump", priority = "High", group = "MyTeams", facilityId = Organization.FacilityId },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var row = Assert.Single(ItemsOf(await Admin.ReadAsync(Path)));
        Assert.Equal("Late pumps", TextOf(row, "name"));
        Assert.Equal("MyTeams", TextOf(row.GetProperty("filter"), "group"));
        Assert.Equal(Organization.FacilityId, row.GetProperty("filter").GetProperty("facilityId").GetGuid());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("filter").GetProperty("status").ValueKind);

        var changed = await Admin.PutAsync(
            $"{Path}/{created.Id}", new { version = 1, name = "Mine", filter = new { stage = "Started" } });
        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal("Started", TextOf(changed.Body.GetProperty("filter"), "stage"));

        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await Admin.DeleteAsync($"{Path}/{created.Id}?version=1")).Refusal);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Path}/{created.Id}?version=2")).Status);
        Assert.Empty(ItemsOf(await Admin.ReadAsync(Path)));
    }

    /// <summary>The database opens the rows only for their person, also for an administrator.</summary>
    [Fact]
    public async Task NobodyElseSeesOrChangesAFilter()
    {
        var person = await SignInAsync("tech", Role.Technician);
        var created = await person.Client.PostAsync(Path, New("Mine"));

        Assert.Empty(ItemsOf(await Admin.ReadAsync(Path)));
        Assert.Equal(
            NotFound,
            (await Admin.PutAsync($"{Path}/{created.Id}", new { version = 1, name = "X", filter = new { } })).Refusal);
        Assert.Equal(NotFound, (await Admin.DeleteAsync($"{Path}/{created.Id}?version=1")).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsync(Path, New("Mine"))).Status);
    }

    [Fact]
    public async Task WrongFiltersAreRefused()
    {
        await Admin.PostAsync(Path, New("Mine"));
        Assert.Equal((HttpStatusCode.Conflict, "saved_filter.name_taken"), (await Admin.PostAsync(Path, New("Mine"))).Refusal);
        Assert.Equal(["name"], (await Admin.PostAsync(Path, New(" "))).Fields);
        Assert.Equal(
            ["filter"], (await Admin.PostAsync(Path, new { name = "Robot", filter = new { source = "AiAnomaly" } })).Fields);
        Assert.Equal(
            ["to"],
            (await Admin.PostAsync(Path, new { name = "Days", filter = new { from = "2026-05-02", to = "2026-05-01" } })).Fields);
    }

    [Fact]
    public async Task APersonKeepsFiftyFilters()
    {
        foreach (var number in Enumerable.Range(1, MostFilters))
        {
            Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsync(Path, New($"Filter {number}"))).Status);
        }

        Assert.Equal((HttpStatusCode.Conflict, "saved_filter.limit_reached"), (await Admin.PostAsync(Path, New("More"))).Refusal);
    }

    private static object New(string name) => new { name, filter = new { status = "Open" } };
}
