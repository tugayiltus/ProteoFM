using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ClosureTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private OrganizationClient technician = null!;
    private Guid member;
    private Guid workType;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
        technician = await SignInAsync("tech", Role.Technician);
        member = await admin.MemberAsync(EmailOf("tech"));
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task APlannerWithoutAPartInTheWorkClosesIt()
    {
        var id = await DeliveredAsync();

        var closed = await ActAsync(admin, id, "close");

        Assert.Equal(HttpStatusCode.OK, closed.Status);
        Assert.Equal("Closed", closed.Body.GetProperty("status").GetString());
        Assert.NotEqual(default, closed.Body.GetProperty("closedAt").GetDateTimeOffset());
        Assert.Equal(WrongStatus, (await ActAsync(admin, id, "close")).Refusal);
        Assert.Equal(WrongStatus, (await ReviewAsync(admin, id, "return")).Refusal);
    }

    [Fact]
    public async Task TheAssigneeDoesNotReviewTheirOwnWorkEvenAsAPlanner()
    {
        var id = await DeliveredAsync();
        await MakePlannerAsync("tech");

        Assert.False((await technician.ReadAsync($"work-orders/{id}")).GetProperty("canReview").GetBoolean());
        Assert.Equal(Forbidden, (await ActAsync(technician, id, "close")).Refusal);
        Assert.Equal(Forbidden, (await ReviewAsync(technician, id, "return")).Refusal);
        Assert.True((await admin.ReadAsync($"work-orders/{id}")).GetProperty("canReview").GetBoolean());
        await ActAsync(admin, id, "close");
        Assert.Equal(Forbidden, (await ReviewAsync(technician, id, "reopen")).Refusal);
    }

    [Fact]
    public async Task AFormerWorkerDoesNotReviewWhatSomebodyElseDelivered()
    {
        var former = await SignInAsync("former", Role.Technician);
        var first = await admin.MemberAsync(EmailOf("former"));
        var id = await CreateAsync(new { assigneeId = first });
        await ActAsync(former, id, "start");
        await AssignAsync(id, member);
        await ActAsync(technician, id, "start");
        await SubmitAsync(technician, id);
        await MakePlannerAsync("former");

        Assert.Equal(Forbidden, (await ActAsync(former, id, "close")).Refusal);
        Assert.Equal(Forbidden, (await ReviewAsync(former, id, "return")).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(admin, id, "close")).Status);
    }

    [Fact]
    public async Task ReturnedWorkKeepsWhatWasDeliveredAndStartsNoTimer()
    {
        var id = await DeliveredAsync();
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await ReviewAsync(admin, id, "return", " ")).Refusal);

        var returned = await ReviewAsync(admin, id, "return", " The seal still leaks. ");

        Assert.Equal(HttpStatusCode.OK, returned.Status);
        Assert.Equal("InProgress", returned.Body.GetProperty("status").GetString());
        Assert.Equal("The seal still leaks.", returned.Body.GetProperty("reviewNote").GetString());
        Assert.Equal("Done.", returned.Body.GetProperty("solution").GetString());
        Assert.Equal(0, await RunningAsync(id));

        // The technician decides when the time goes on.
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(technician, id, "resume")).Status);
        Assert.Equal(1, await RunningAsync(id));
        Assert.Equal(
            (HttpStatusCode.Conflict, "work_order.timer_running"), (await ActAsync(technician, id, "resume")).Refusal);
        var again = await SubmitAsync(technician, id);
        Assert.Null(again.Body.GetProperty("reviewNote").GetString());
    }

    [Fact]
    public async Task AReturnAndAReopeningStartANewRound()
    {
        var id = await DeliveredAsync();
        api.Clock.Advance(TimeSpan.FromHours(1));
        await ReviewAsync(admin, id, "return");
        Assert.Equal(api.Clock.GetUtcNow().UtcDateTime, await RoundAsync(id), TimeSpan.FromSeconds(1));

        await SubmitAsync(technician, id);
        await ActAsync(admin, id, "close");
        api.Clock.Advance(TimeSpan.FromHours(1));
        await ReviewAsync(admin, id, "reopen");
        var reopened = await RoundAsync(id);
        Assert.Equal(api.Clock.GetUtcNow().UtcDateTime, reopened, TimeSpan.FromSeconds(1));

        api.Clock.Advance(TimeSpan.FromHours(1));
        await ActAsync(technician, id, "start");
        Assert.Equal(reopened, await RoundAsync(id));
    }

    [Fact]
    public async Task ReopenedWorkGoesBackToItsPersonAndNeedsAReason()
    {
        var id = await DeliveredAsync();
        Assert.Equal(WrongStatus, (await ReviewAsync(admin, id, "reopen")).Refusal);
        await ActAsync(admin, id, "close");
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await ReviewAsync(admin, id, "reopen", "")).Refusal);

        var reopened = await ReviewAsync(admin, id, "reopen");

        Assert.Equal("Assigned", reopened.Body.GetProperty("status").GetString());
        Assert.Equal(member, reopened.Body.GetProperty("assignee").GetProperty("id").GetGuid());
        Assert.Null(reopened.Body.GetProperty("closedAt").GetString());
    }

    [Fact]
    public async Task ReopenedWorkIsOpenWhenItsPersonIsNoTechnicianAnyMore()
    {
        var id = await DeliveredAsync();
        await ActAsync(admin, id, "close");
        await organization.ExecuteAsync(
            "DELETE FROM identity.role_assignments WHERE membership_id = $1", member);

        var reopened = await ReviewAsync(admin, id, "reopen");

        Assert.Equal("Open", reopened.Body.GetProperty("status").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, reopened.Body.GetProperty("assignee").ValueKind);
        Assert.Equal(member.ToString(), await organization.ExecuteAsync(
            "SELECT details->>'fromId' FROM platform.audit_events WHERE subject_id = $1 AND action = 'work_order.reopened'",
            id));
    }

    [Fact]
    public async Task ClosingAndReturningAtTheSameMomentLetOneWin()
    {
        var id = await DeliveredAsync();
        var version = await VersionAsync(id);

        var answers = await Task.WhenAll(
            admin.PostAsync($"work-orders/{id}/close", new { version }),
            admin.PostAsync($"work-orders/{id}/return", new { version, reason = "Leaks." }));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task TheAssetAndThePortalShowTheEndAndTheReopening()
    {
        var requester = await SignInAsync("asks", Role.Requester);
        var asset = await AssetAsync();
        var category = (await admin.PostAsync("request-categories", new { name = "Water", priority = "Low" })).Id;
        var id = (await requester.PostAsync("requests", new
        {
            facilityId = organization.FacilityId,
            assetId = asset,
            categoryId = category,
            title = "Leak",
            description = "Water.",
        })).Id;
        await admin.PostAsync($"work-orders/{id}/approve", new
        {
            version = 1,
            workTypeId = workType,
            priority = "Low",
            assignment = new { assigneeId = member },
        });
        await ActAsync(technician, id, "start");
        await SubmitAsync(technician, id);

        await ActAsync(admin, id, "close");
        Assert.Equal("Done", await PortalAsync(requester, id));
        await ReviewAsync(admin, id, "reopen");
        Assert.Equal("Accepted", await PortalAsync(requester, id));

        var history = (await admin.ReadAsync($"assets/{asset}/history")).GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("action").GetString()).Take(2);
        Assert.Equal(["asset.work_reopened", "asset.work_closed"], history);
    }

    private static async Task<string?> PortalAsync(OrganizationClient requester, Guid id) =>
        (await requester.ReadAsync($"requests/mine/{id}")).GetProperty("status").GetString();

    private string EmailOf(string name) => $"{name}@{organization.Slug}.test";

    private async Task<Guid> DeliveredAsync()
    {
        var id = await CreateAsync(new { assigneeId = member });
        await ActAsync(technician, id, "start");
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(technician, id)).Status);
        return id;
    }

    private async Task<Guid> CreateAsync(object assignment)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = organization.FacilityId,
            workTypeId = workType,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            assignment,
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<Guid> AssetAsync()
    {
        var kind = await admin.PostAsync("asset-categories", new { code = "P", name = "Pump" });
        var asset = await admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = kind.Id,
            facilityId = organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }

    private async Task AssignAsync(Guid id, Guid assigneeId)
    {
        var moved = await admin.PutAsync($"work-orders/{id}/assignment", new { version = await VersionAsync(id), assigneeId });
        Assert.Equal(HttpStatusCode.OK, moved.Status);
    }

    private async Task<Answer> ActAsync(OrganizationClient person, Guid id, string action) =>
        await person.PostAsync($"work-orders/{id}/{action}", new { version = await VersionAsync(id) });

    private async Task<Answer> ReviewAsync(
        OrganizationClient person, Guid id, string action, string reason = "It leaks again.") =>
        await person.PostAsync($"work-orders/{id}/{action}", new { version = await VersionAsync(id), reason });

    private async Task<Answer> SubmitAsync(OrganizationClient person, Guid id) => await person.PostAsync(
        $"work-orders/{id}/submit", new { version = await VersionAsync(id), solution = "Done." });

    private async Task<int> VersionAsync(Guid id) => (int)(await organization.ExecuteAsync(
        "SELECT version FROM org.work_orders WHERE id = $1", id))!;

    private async Task<DateTime> RoundAsync(Guid id) => (DateTime)(await organization.ExecuteAsync(
        "SELECT round_started_at FROM org.work_orders WHERE id = $1", id))!;

    private async Task<int> RunningAsync(Guid id) => (int)(await organization.ExecuteAsync(
        "SELECT count(*)::int FROM org.time_entries WHERE work_order_id = $1 AND ended_at IS NULL", id))!;

    private Task<object?> MakePlannerAsync(string name) => organization.ExecuteAsync(
        "INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at) "
        + "SELECT gen_random_uuid(), m.tenant_id, m.id, $2, 'Planner', now() FROM identity.memberships m "
        + "JOIN identity.users u ON u.id = m.user_id WHERE u.email = $1",
        EmailOf(name), organization.FacilityId);

    private async Task<OrganizationClient> SignInAsync(string name, Role role)
    {
        await organization.AddMemberAsync(EmailOf(name), role);
        return new OrganizationClient(await api.SignInAsync(organization, EmailOf(name)), organization);
    }
}
