using System.Globalization;
using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The figures of the start page and of the week. Each one is compared with the list that it opens.</summary>
public sealed class WorkOverviewTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private const string Overview = "dashboard/overview";

    [Fact]
    public async Task EachFigureOpensItsRecords()
    {
        var person = await SignInAsync("tech", Role.Technician);
        var team = await CreateTeamAsync(person.Member);
        await CreateWorkAsync();
        await CreateWorkAsync(person.Member, team);
        var begun = await CreateWorkAsync(person.Member);
        await ActAsync(person.Client, begun, "start");
        var done = await CreateWorkAsync(person.Member);
        await ActAsync(person.Client, done, "start");
        await ActAsync(person.Client, done, "submit", version => new { version, solution = "New seal." });
        await ActAsync(Admin, done, "close");
        await RequestAsync(person.Client);

        var page = await Admin.ReadAsync(Overview);

        Assert.Equal((2, 0, 1, 1), StagesOf(page.GetProperty("allTime")));
        foreach (var (name, days) in new[] { ("allTime", ""), ("today", "&today=true") })
        {
            var stages = page.GetProperty(name);
            foreach (var stage in new[] { "New", "Read", "Started", "Completed" })
            {
                Assert.Equal(
                    await TotalAsync(Admin, $"stage={stage}{days}"), stages.GetProperty(stage.ToLowerInvariant()).GetInt32());
            }
        }

        var since = TextOf(page, "completedSince");
        var type = Assert.Single(page.GetProperty("types").EnumerateArray());
        Assert.Equal(await TotalAsync(Admin, $"stage=New&workTypeId={WorkType}"), type.GetProperty("waiting").GetInt32());
        Assert.Equal(1, type.GetProperty("completed").GetInt32());
        Assert.Equal(1, await TotalAsync(Admin, $"measure=Completed&from={since}&workTypeId={WorkType}"));
        Assert.Equal(
            await TotalAsync(Admin, "measure=Open&priority=High"), page.GetProperty("highPriority").GetInt32());
        Assert.Equal(1, page.GetProperty("waitingForApproval").GetInt32());
        Assert.Equal(1, await TotalAsync(Admin, "measure=WaitingForApproval"));
    }

    /// <summary>Work that is mine and that my team holds is in both groups and once in all of them together.</summary>
    [Fact]
    public async Task WorkInTwoGroupsCountsOnce()
    {
        var person = await SignInAsync("tech", Role.Technician);
        var team = await CreateTeamAsync(person.Member);
        await CreateWorkAsync(person.Member, team);
        await CreateWorkAsync(team: team);

        var groups = (await person.Client.ReadAsync(Overview)).GetProperty("groups").EnumerateArray()
            .ToDictionary(row => TextOf(row, "group")!, row => row.GetProperty("open").GetInt32());

        Assert.Equal((1, 2, 2), (groups["AssignedToMe"], groups["MyTeams"], groups["AllMine"]));
        foreach (var (group, count) in groups)
        {
            Assert.Equal(await TotalAsync(person.Client, $"measure=Open&group={group}"), count);
        }
    }

    [Fact]
    public async Task ATechnicianGetsNoFiguresOfPlannersAndReports()
    {
        var person = await SignInAsync("tech", Role.Technician);

        var page = await person.Client.ReadAsync(Overview);

        Assert.Equal(JsonValueKind.Null, page.GetProperty("waitingForApproval").ValueKind);
        Assert.Equal(JsonValueKind.Null, page.GetProperty("repairTarget").ValueKind);
    }

    [Fact]
    public async Task ADepartmentShowsTheStepsOfItsWork()
    {
        var department = await Admin.PostAsync("departments", new { code = "D", name = "Care" });
        await CreateWorkAsync();
        var work = await CreateWorkAsync();
        await Admin.PutAsync($"work-orders/{work}/assignment", new { version = 1, departmentId = department.Id });

        var row = Assert.Single((await Admin.ReadAsync(Overview)).GetProperty("departments").EnumerateArray());

        Assert.Equal("Care", TextOf(row, "name"));
        Assert.Equal((1, 0, 0, 0), StagesOf(row.GetProperty("stages")));
        Assert.Equal(1, await TotalAsync(Admin, $"stage=New&today=true&departmentId={department.Id}"));
    }

    [Fact]
    public async Task ACriticalAssetShowsItsLastFaultAndAWarning()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var critical = await AssetAsync("P-1", "Critical", category.Id);
        await AssetAsync("P-2", "Low", category.Id);
        Assert.Equal("None", TextOf(await OnlyAssetAsync(), "warning"));
        Assert.Equal(JsonValueKind.Null, (await OnlyAssetAsync()).GetProperty("lastFaultAt").ValueKind);

        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            assetId = critical,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assignment = new { },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal("Watch", TextOf(await OnlyAssetAsync(), "warning"));
        Assert.NotEqual(JsonValueKind.Null, (await OnlyAssetAsync()).GetProperty("lastFaultAt").ValueKind);

        await Organization.ExecuteAsync("UPDATE org.assets SET operating_status = 'Down' WHERE id = $1", critical);
        Assert.Equal("Alert", TextOf(await OnlyAssetAsync(), "warning"));
    }

    [Fact]
    public async Task TheWeekShowsWhatIsDueAndWhatWasFinished()
    {
        var person = await SignInAsync("tech", Role.Technician);
        var zone = (string)(await Organization.ExecuteAsync(
            "SELECT time_zone FROM org.facilities WHERE id = $1", Organization.FacilityId))!;
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(Api.Clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime);
        await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            dueAt = Api.Clock.GetUtcNow().AddDays(2),
            assignment = new { assigneeId = person.Member },
        });
        var done = await CreateWorkAsync(person.Member);
        await ActAsync(person.Client, done, "start");
        await ActAsync(person.Client, done, "submit", version => new { version, solution = "New seal." });
        await ActAsync(Admin, done, "close");

        var week = await WeekAsync(person.Client, today, "&group=AssignedToMe");

        Assert.Equal(7, week.Count);
        Assert.Equal((Day(today), 0, 1), week[0]);
        Assert.Equal((Day(today.AddDays(2)), 1, 0), week[2]);
        Assert.Equal((1, 1), (week.Sum(day => day.Due), week.Sum(day => day.Completed)));
        Assert.Equal(1, await TotalAsync(
            person.Client,
            $"group=AssignedToMe&measure=Due&from={Day(today.AddDays(2))}&to={Day(today.AddDays(2))}"));
        Assert.All(await WeekAsync(Admin, today, "&group=AssignedToMe"), day => Assert.Equal((0, 0), (day.Due, day.Completed)));
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync("work-orders/week?from=9999-12-31")).Status);
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static (int, int, int, int) StagesOf(JsonElement stages) => (
        stages.GetProperty("new").GetInt32(), stages.GetProperty("read").GetInt32(),
        stages.GetProperty("started").GetInt32(), stages.GetProperty("completed").GetInt32());

    private static async Task<int> TotalAsync(OrganizationClient person, string filter) =>
        (await person.ReadAsync($"work-orders?{filter}")).GetProperty("total").GetInt32();

    private static async Task<List<(string? Date, int Due, int Completed)>> WeekAsync(
        OrganizationClient person, DateOnly first, string filter) =>
        [
            .. (await person.ReadAsync($"work-orders/week?from={Day(first)}{filter}")).EnumerateArray().Select(day =>
                (TextOf(day, "date"), day.GetProperty("due").GetInt32(), day.GetProperty("completed").GetInt32())),
        ];

    private async Task<JsonElement> OnlyAssetAsync() =>
        Assert.Single((await Admin.ReadAsync(Overview)).GetProperty("criticalAssets").EnumerateArray());

    private async Task<Guid> AssetAsync(string code, string criticality, Guid categoryId)
    {
        var asset = await Admin.PostAsync("assets", new
        {
            code,
            name = code,
            categoryId,
            facilityId = Organization.FacilityId,
            criticality,
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }
}
