using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ActivityTests(DatabaseFixture database) : ReportTestBase(database)
{
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task AnActivityNamesTheRecordAndThePerson()
    {
        var id = await CreateAsync(Member);
        await MoveAsync(Technician, id, "start", version => new { version });

        var page = await Admin.ReadAsync($"activities?actorId={Member}");

        var item = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(1, Number(page, "total"));
        Assert.Equal(id, item.GetProperty("subjectId").GetGuid());
        Assert.Equal("WorkOrder", item.GetProperty("subject").GetString());
        Assert.Equal((await ReadAsync(id)).GetProperty("number").GetString(), item.GetProperty("label").GetString());
        Assert.False(string.IsNullOrEmpty(item.GetProperty("actorName").GetString()));
    }

    [Fact]
    public async Task TheListHoldsAssetsAndNarrowsToAPersonAndASite()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        var other = await Admin.AddFacilityAsync("OTHER");
        var work = await CreateAsync(Member);
        await MoveAsync(Technician, work, "start", version => new { version });

        foreach (var period in new[] { string.Empty, "&today=true" })
        {
            var here = await Admin.ReadAsync($"activities?facilityId={Organization.FacilityId}{period}");
            var elsewhere = await Admin.ReadAsync($"activities?facilityId={other}{period}");
            var person = await Admin.ReadAsync($"activities?actorId={Member}{period}");

            var item = Assert.Single(
                here.GetProperty("items").EnumerateArray(), row => row.GetProperty("subject").GetString() == "Asset");
            Assert.Equal(asset.Id, item.GetProperty("subjectId").GetGuid());
            Assert.Contains(work, Subjects(here));
            Assert.Empty(Subjects(elsewhere));
            Assert.Equal([work], Subjects(person));
        }
    }

    [Fact]
    public async Task ADayOfTheListIsADayOfTheSite()
    {
        var site = await AddSiteAsync("FAR");
        var before = await AddWorkAsync(site);
        var after = await AddWorkAsync(site);
        await MoveEventsAsync(before, Midnight.AddSeconds(-1));
        await MoveEventsAsync(after, Midnight);

        var today = await Admin.ReadAsync($"activities?facilityId={site}&today=true");

        Assert.Equal([after], Subjects(today).Distinct());
    }

    [Fact]
    public async Task APersonSeesOnlyRecordsThatTheyMayOpen()
    {
        var here = await CreateAsync();
        var elsewhere = await AddWorkAsync(await Admin.AddFacilityAsync("OTHER"));
        var planner = await AddPersonAsync("planner", Role.Planner);
        var requester = await AddPersonAsync("requester", Role.Requester);

        Assert.Contains(elsewhere, Subjects(await Admin.ReadAsync("activities")));
        var seen = Subjects(await planner.ReadAsync("activities")).ToList();
        Assert.Contains(here, seen);
        Assert.DoesNotContain(elsewhere, seen);
        Assert.Equal(Forbidden, Of(await requester.GetAsync("activities")));
    }

    [Fact]
    public async Task ATechnicianSeesOnlyTheEventsOfTheirWork()
    {
        var own = await CreateAsync(Member);
        await CreateAsync();

        Assert.Equal([own], Subjects(await Technician.ReadAsync("activities")).Distinct());
    }

    [Fact]
    public async Task ARightThatIsTakenAwayHidesTheActivityAtOnce()
    {
        var id = await CreateAsync();
        var planner = await AddPersonAsync("planner", Role.Planner);
        Assert.Contains(id, Subjects(await planner.ReadAsync("activities")));

        await ChangeRoleAsync("planner", Role.Requester);

        Assert.Equal(Forbidden, Of(await planner.GetAsync("activities")));
    }

    private Task<object?> MoveEventsAsync(Guid id, DateTimeOffset time) => Organization.ExecuteAsync(
        "UPDATE platform.audit_events SET occurred_at = $2 WHERE subject_id = $1", id, time);

    private static IEnumerable<Guid> Subjects(System.Text.Json.JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("subjectId").GetGuid());
}
