using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(RunsAlone))]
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
    public async Task WorkThatWaitsForAReviewIsLateEverywhereOnceItsTargetHasPassed()
    {
        await PublishAsync(resolution: 60);
        var submitted = await CreateAsync(Member);
        await DeliverAsync(submitted);
        var planned = await CreateAsync(Member);
        await SetDueAsync(planned, Now.AddDays(1));
        await DeliverAsync(planned);

        // Last, because the timer of started work keeps the same person from starting other work.
        var working = await CreateAsync(Member);
        var started = await MoveAsync(Technician, working, "start", version => new { version });
        Assert.Equal(HttpStatusCode.OK, started.Status);

        Api.Clock.Advance(TimeSpan.FromMinutes(61));

        Guid[] late = [.. new[] { submitted, working }.Order()];
        var report = await Admin.ReadAsync("reports/work-orders");
        Assert.Equal(late, Ids(await Admin.ReadAsync("work-orders?measure=Overdue")));
        Assert.Equal(late.Length, Number(await Admin.ReadAsync("work-orders/summary"), "overdue"));
        Assert.Equal(late.Length, Number(report.GetProperty("totals"), "overdue"));
        Assert.Equal(late, Ids(await Technician.ReadAsync("work-orders?group=AssignedToMe&measure=Overdue")));
        Assert.Equal("PendingReview", (await ReadAsync(submitted)).GetProperty("status").GetString());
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
    [InlineData("Overdue", "overdue")]
    [InlineData("Unassigned", "unassigned")]
    [InlineData("Cancelled", "cancelled")]
    public async Task ACardOfTodayAndItsListShowTheSameWork(string measure, string card)
    {
        var late = await CreateAsync(Member);
        await SetDueAsync(late, Now.AddHours(-1));
        var free = await CreateAsync();
        var ended = await CreateAsync(Member);
        await MoveAsync(Admin, ended, "cancel", version => new { version, reason = "Not needed." });
        var expected = measure switch { "Overdue" => late, "Unassigned" => free, _ => ended };

        var summary = await Admin.ReadAsync("work-orders/summary?today=true");
        var list = await Admin.ReadAsync($"work-orders?measure={measure}&today=true");

        Assert.Equal([expected], Ids(list));
        Assert.Equal(1, Number(summary, card));
    }

    [Theory]
    [InlineData("")]
    [InlineData("&today=true")]
    public async Task ARequestThatNeverWasApprovedIsNotCancelledWork(string period)
    {
        var (_, _, cancelled) = await EndRequestsAsync();

        var summary = await Admin.ReadAsync($"work-orders/summary?facilityId={Organization.FacilityId}{period}");
        var list = await Admin.ReadAsync($"work-orders?measure=Cancelled{period}");

        Assert.Equal(1, Number(summary, "cancelled"));
        Assert.Equal([cancelled], Ids(list));
    }

    [Fact]
    public async Task ThePlainListKeepsRequestsThatWereNeverApproved()
    {
        var (rejected, withdrawn, cancelled) = await EndRequestsAsync();

        Assert.Equal(new[] { rejected, withdrawn, cancelled }.Order(), Ids(await Admin.ReadAsync("work-orders")));
    }

    [Fact]
    public async Task ADayOfAClockChangeHasTwentyThreeHours()
    {
        var site = await AddSiteAsync("BER", "Europe/Berlin");
        var begin = new DateTimeOffset(2026, 3, 28, 23, 0, 0, TimeSpan.Zero);
        var end = begin.AddHours(23);
        await CloseAtAsync(await AddWorkAsync(site), begin.AddSeconds(-1));
        var first = await AddWorkAsync(site);
        await CloseAtAsync(first, begin);
        var last = await AddWorkAsync(site);
        await CloseAtAsync(last, end.AddSeconds(-1));
        await CloseAtAsync(await AddWorkAsync(site), end);

        var list = await Admin.ReadAsync("work-orders?measure=Completed&from=2026-03-29&to=2026-03-29");

        Assert.Equal(new[] { first, last }.Order(), Ids(list));
    }

    [Fact]
    public async Task EachSiteHasItsOwnDayInOneQuery()
    {
        var east = await AddSiteAsync("EAST", "Pacific/Kiritimati");
        var west = await AddSiteAsync("WEST", "Pacific/Pago_Pago");
        var noon = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        var expected = new List<Guid>();
        foreach (var (site, closedAt, isInside) in new[]
        {
            (east, noon.AddDays(-1), true), (west, noon.AddDays(-1), false),
            (east, noon, false), (west, noon, true),
        })
        {
            var id = await AddWorkAsync(site);
            await CloseAtAsync(id, closedAt);
            if (isInside)
            {
                expected.Add(id);
            }
        }

        var list = await Admin.ReadAsync("work-orders?measure=Completed&from=2026-03-10&to=2026-03-10");
        var summary = await Admin.ReadAsync("work-orders/summary?from=2026-03-10&to=2026-03-10");

        Assert.Equal(expected.Order(), Ids(list));
        Assert.Equal(2, Number(summary, "completed"));
    }

    [Theory]
    [InlineData("status=99", "status")]
    [InlineData("priority=99", "priority")]
    [InlineData("measure=99", "measure")]
    [InlineData("group=99", "group")]
    public async Task AnUnknownNumberForANameIsRefused(string query, string field)
    {
        var refused = await Admin.GetAsync($"work-orders?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal([field], refused.Fields);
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
    public async Task AFigureIsLeftOutAtASiteWhereThePersonHasNoRightForIt()
    {
        var technicians = await AddSiteAsync("TECH");
        var requesters = await AddSiteAsync("ASK");
        await AddWorkAsync(Organization.FacilityId);
        var assigned = await AddWorkAsync(technicians);
        await AddWorkAsync(requesters);
        var person = await AddPersonAsync("mixed", Role.Planner);
        var member = await Admin.MemberAsync($"mixed@{Organization.Slug}.test");
        await GrantAsync(member, technicians, Role.Technician);
        await GrantAsync(member, requesters, Role.Requester);

        // A technician sees only the work that is assigned to them.
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Assigned', assignee_id = $2 WHERE id = $1", assigned, member);

        var everywhere = await person.ReadAsync("dashboard");
        var planned = await person.ReadAsync($"dashboard?facilityId={Organization.FacilityId}");
        var worked = await person.ReadAsync($"dashboard?facilityId={technicians}");
        var asked = await person.ReadAsync($"dashboard?facilityId={requesters}");

        Assert.Equal(2, Number(everywhere.GetProperty("summary"), "open"));
        Assert.Equal(1, Number(planned.GetProperty("summary"), "open"));
        Assert.Equal(0, Number(planned.GetProperty("summary"), "waitingForApproval"));
        Assert.Equal(0, Number(planned.GetProperty("repairTime"), "count"));
        Assert.Equal(1, Number(worked.GetProperty("summary"), "open"));
        Assert.Null(worked.GetProperty("summary").GetProperty("waitingForApproval").GetString());
        Assert.Null(worked.GetProperty("repairTime").GetString());
        Assert.Equal(0, Number(worked.GetProperty("criticalAssets"), "total"));
        Assert.Null(asked.GetProperty("summary").GetString());
        Assert.Null(asked.GetProperty("repairTime").GetString());
        Assert.Null(asked.GetProperty("criticalAssets").GetString());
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

    private Task<object?> GrantAsync(Guid member, Guid facility, Role role) => Organization.ExecuteAsync(
        "INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at) "
        + "VALUES (gen_random_uuid(), $1, $2, $3, $4, now())", Organization.Id, member, facility, role.ToString());

    private static IEnumerable<string?> Names(System.Text.Json.JsonElement names) =>
        names.EnumerateArray().Select(name => name.GetString());
}
