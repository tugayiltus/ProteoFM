using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class DashboardTests(DatabaseFixture database) : ReportTestBase(database)
{
    [Fact]
    public async Task ACardAndItsListShowTheSameWorkAroundMidnightOfTheSite()
    {
        var site = await AddSiteAsync("FAR");
        var yesterday = await AddWorkAsync(site);
        var first = await AddWorkAsync(site);
        var last = await AddWorkAsync(site);
        var tomorrow = await AddWorkAsync(site);
        await SetDueAsync(yesterday, Midnight.AddSeconds(-1));
        await SetDueAsync(first, Midnight);
        await SetDueAsync(last, Midnight.AddDays(1).AddSeconds(-1));
        await SetDueAsync(tomorrow, Midnight.AddDays(1));

        var summary = await Admin.ReadAsync($"work-orders/summary?facilityId={site}");
        var list = await Admin.ReadAsync($"work-orders?facilityId={site}&measure=DueToday");

        Assert.Equal(new[] { first, last }.Order(), Ids(list));
        Assert.Equal(2, Number(summary, "dueToday"));
        Assert.Equal(4, Number(summary, "open"));
    }

    [Fact]
    public async Task CompletedWorkBelongsToTheDayOfItsSite()
    {
        var site = await AddSiteAsync("FAR");
        var before = await AddWorkAsync(site);
        var after = await AddWorkAsync(site);
        await CloseAtAsync(before, Midnight.AddSeconds(-1));
        await CloseAtAsync(after, Midnight);

        var summary = await Admin.ReadAsync("work-orders/summary?today=true");
        var list = await Admin.ReadAsync("work-orders?measure=Completed&today=true");
        var all = await Admin.ReadAsync("work-orders/summary");

        Assert.Equal([after], Ids(list));
        Assert.Equal(1, Number(summary, "completed"));
        Assert.Equal(2, Number(all, "completed"));
    }

    [Fact]
    public async Task CancelledWorkCountsOnTheDayOfItsCancellation()
    {
        var id = await CreateAsync();
        await MoveAsync(Admin, id, "cancel", version => new { version, reason = "Not needed." });

        var today = await Admin.ReadAsync("work-orders?measure=Cancelled&today=true");
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET created_at = created_at - interval '3 days' WHERE id = $1", id);
        await Organization.ExecuteAsync(
            "UPDATE platform.audit_events SET occurred_at = occurred_at - interval '2 days' WHERE subject_id = $1", id);
        var later = await Admin.ReadAsync("work-orders?measure=Cancelled&today=true");
        var summary = await Admin.ReadAsync("work-orders/summary");

        Assert.Equal([id], Ids(today));
        Assert.Empty(Ids(later));
        Assert.Equal(1, Number(summary, "cancelled"));
        Assert.Equal(0, Number(summary, "open"));
    }

    [Fact]
    public async Task ATargetThatStandsStillIsNotOverdue()
    {
        await PublishAsync(resolution: 60);
        var running = await CreateAsync(Member);
        var paused = await CreateAsync(Member);
        await MoveAsync(Technician, paused, "start", version => new { version });
        var held = await MoveAsync(
            Technician, paused, "hold", version => new { version, reason = "Parts", note = "Waiting for a seal." });
        Assert.Equal(HttpStatusCode.OK, held.Status);

        Api.Clock.Advance(TimeSpan.FromMinutes(61));

        Assert.Equal([running], Ids(await Admin.ReadAsync("work-orders?measure=Overdue")));
        Assert.Equal(1, Number(await Admin.ReadAsync("work-orders/summary"), "overdue"));
    }

    [Fact]
    public async Task AFigureWithoutAPersonCountsOnlyOpenWork()
    {
        var free = await CreateAsync();
        await CreateAsync(Member);

        Assert.Equal([free], Ids(await Admin.ReadAsync("work-orders?measure=Unassigned")));
        Assert.Equal(1, Number(await Admin.ReadAsync("work-orders/summary"), "unassigned"));
    }

    [Fact]
    public async Task ARequestThatWaitsIsCountedAloneAndNotAsWork()
    {
        var category = await Admin.PostAsync("request-categories", new { name = "Heating", priority = "High" });
        var sent = await Admin.PostAsync("requests", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category.Id,
            title = "No heat",
            description = "The room stays cold.",
        });
        Assert.Equal(HttpStatusCode.Created, sent.Status);

        var summary = await Admin.ReadAsync("work-orders/summary");

        Assert.Equal(1, Number(summary, "waitingForApproval"));
        Assert.Equal(0, Number(summary, "open"));
        Assert.Equal([sent.Id], Ids(await Admin.ReadAsync("work-orders?measure=WaitingForApproval")));
        Assert.Empty(Ids(await Admin.ReadAsync("work-orders")));
    }

    [Theory]
    [InlineData("today=true&from=2026-12-01", "from")]
    [InlineData("from=2026-12-02&to=2026-12-01", "to")]
    public async Task APeriodWithAMistakeIsRefused(string query, string field)
    {
        var refused = await Admin.GetAsync($"work-orders/summary?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(field, refused.Fields);
    }

    [Fact]
    public async Task ThePageShowsEachRoleItsOwnParts()
    {
        await CreateAsync(Member);
        await CreateAsync();
        var requester = await AddPersonAsync("requester", Role.Requester);

        var admins = await Admin.ReadAsync("dashboard");
        var technicians = await Technician.ReadAsync("dashboard");
        var requesters = await requester.ReadAsync("dashboard");

        Assert.Equal(2, Number(admins.GetProperty("summary"), "open"));
        Assert.Equal(0, Number(admins.GetProperty("summary"), "waitingForApproval"));
        Assert.Equal(0, Number(admins.GetProperty("repairTime"), "count"));
        Assert.Contains("Reports", Names(admins.GetProperty("shortcuts")));
        Assert.Null(technicians.GetProperty("summary").GetProperty("waitingForApproval").GetString());
        Assert.Null(technicians.GetProperty("repairTime").GetString());
        Assert.DoesNotContain("Reports", Names(technicians.GetProperty("shortcuts")));
        Assert.Null(requesters.GetProperty("summary").GetString());
        Assert.Null(requesters.GetProperty("criticalAssets").GetString());
        Assert.Equal(0, requesters.GetProperty("activities").GetArrayLength());
        Assert.Equal(["NewRequest", "ScanLabel"], Names(requesters.GetProperty("shortcuts")).Order());
    }

    [Fact]
    public async Task ThePageCountsCriticalAssetsThatDoNotRun()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        foreach (var (code, criticality) in new[] { ("P-1", "Critical"), ("P-2", "Critical"), ("P-3", "Low") })
        {
            var asset = await Admin.PostAsync(
                "assets",
                new { code, name = code, categoryId = category.Id, facilityId = Organization.FacilityId, criticality });
            Assert.Equal(HttpStatusCode.Created, asset.Status);
        }

        await Organization.ExecuteAsync(
            "UPDATE org.assets SET operating_status = 'Down' WHERE tenant_id = $1 AND code IN ('P-2', 'P-3')",
            Organization.Id);

        var critical = (await Admin.ReadAsync("dashboard")).GetProperty("criticalAssets");

        Assert.Equal(2, Number(critical, "total"));
        Assert.Equal(1, Number(critical, "notRunning"));
        Assert.Equal(
            "P-2", Assert.Single(critical.GetProperty("assets").EnumerateArray()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task TheRepairTimeRunsFromTheBeginningToTheDelivery()
    {
        var id = await CreateAsync(Member);
        Api.Clock.Advance(TimeSpan.FromMinutes(90));
        await DeliverAsync(id);
        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(
            HttpStatusCode.OK, (await MoveAsync(Admin, id, "close", version => new { version })).Status);

        var repair = (await Admin.ReadAsync("dashboard?from=2026-01-01")).GetProperty("repairTime");

        Assert.Equal(1, Number(repair, "count"));
        Assert.Equal(1.5, repair.GetProperty("averageHours").GetDouble(), 0.05);
    }

    [Fact]
    public async Task TwoOrganizationsNeverShareAFigure()
    {
        await CreateAsync();
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        var page = await stranger.ReadAsync($"dashboard?facilityId={Organization.FacilityId}");
        var activities = await stranger.ReadAsync($"activities?facilityId={Organization.FacilityId}");

        Assert.Equal(0, Number((await stranger.ReadAsync("work-orders/summary")), "open"));
        Assert.Equal(0, Number(page.GetProperty("summary"), "open"));
        Assert.Equal(0, page.GetProperty("activities").GetArrayLength());
        Assert.Equal(0, Number(activities, "total"));
    }

    private static IEnumerable<string?> Names(System.Text.Json.JsonElement names) =>
        names.EnumerateArray().Select(name => name.GetString());
}
