using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class BulkTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) InvalidItems = (HttpStatusCode.UnprocessableEntity, "bulk.invalid_items");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private Guid workType;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task EachRecordIsCheckedAndSavedByItself()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var member = await TechnicianAsync();
        var changed = await CreateAsync("Changed meanwhile");
        var outside = await CreateAsync("Out of scope", await admin.AddFacilityAsync("SOUTH"));
        var final = await CreateAsync("Already cancelled");
        var good = await CreateAsync("Pump");
        await AssignOneAsync(changed, 1, member);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"work-orders/{final}/cancel", new { version = 1, reason = "No" })).Status);

        var answer = await AssignAsync(planner, member, (changed, 1), (outside, 1), (final, 2), (good, 1));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal(
            [
                (changed, false, "version.conflict"), (outside, false, "not_found"),
                (final, false, "work_order.wrong_status"), (good, true, null),
            ],
            ResultsOf(answer));
        Assert.Equal(("Assigned", 2), await StateOfAsync(good));
        Assert.Equal(("Open", 1), await StateOfAsync(outside));
        Assert.Equal(("Cancelled", 2), await StateOfAsync(final));
    }

    [Fact]
    public async Task ACancellationKeepsTheReasonOnEachRecord()
    {
        var one = await CreateAsync("Pump");
        var two = await CreateAsync("Door");

        var answer = await admin.PostAsync("work-orders/bulk/cancel", new { items = Items((one, 1), (two, 7)), reason = " Sold " });

        Assert.Equal([(one, true, null), (two, false, "version.conflict")], ResultsOf(answer));
        var cancelled = await admin.ReadAsync($"work-orders/{one}");
        Assert.Equal("Sold", cancelled.GetProperty("cancelReason").GetString());
        Assert.Equal(("Open", 1), await StateOfAsync(two));
    }

    [Fact]
    public async Task ACancellationWithoutAReasonChangesNothing()
    {
        var work = await CreateAsync("Pump");

        var answer = await admin.PostAsync("work-orders/bulk/cancel", new { items = Items((work, 1)), reason = " " });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), answer.Refusal);
        Assert.Equal(("Open", 1), await StateOfAsync(work));
    }

    [Fact]
    public async Task AWrongListIsRefusedBeforeAnythingChanges()
    {
        var member = await TechnicianAsync();
        var work = await CreateAsync("Pump");
        var many = Enumerable.Range(0, 50).Select(_ => (Guid.NewGuid(), 1)).Prepend((work, 1)).ToArray();

        Assert.Equal(InvalidItems, (await AssignAsync(admin, member)).Refusal);
        Assert.Equal(InvalidItems, (await AssignAsync(admin, member, many)).Refusal);
        Assert.Equal(InvalidItems, (await AssignAsync(admin, member, (work, 1), (work, 2))).Refusal);
        Assert.Equal(InvalidItems, (await AssignAsync(admin, member, (work, 1), (Guid.Empty, 1))).Refusal);
        Assert.Equal(("Open", 1), await StateOfAsync(work));
        Assert.Equal(50, ResultsOf(await AssignAsync(admin, member, many[..50])).Count);
        Assert.Equal(("Assigned", 2), await StateOfAsync(work));
    }

    [Fact]
    public async Task ARepeatGivesTheSameResultsAndChangesNothingTwice()
    {
        var member = await TechnicianAsync();
        var good = await CreateAsync("Pump");
        var old = await CreateAsync("Door");
        var body = new { items = Items((good, 1), (old, 9)), assigneeId = member };

        var first = await admin.PostAsync("work-orders/bulk/assign", body, "bulk-1");
        var second = await admin.PostAsync("work-orders/bulk/assign", body, "bulk-1");
        var other = await admin.PostAsync(
            "work-orders/bulk/assign", new { items = Items((old, 1)), assigneeId = member }, "bulk-1");

        Assert.Equal([(good, true, null), (old, false, "version.conflict")], ResultsOf(first));
        Assert.Equal(ResultsOf(first), ResultsOf(second));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "idempotency.mismatch"), other.Refusal);
        Assert.Equal(("Assigned", 2), await StateOfAsync(good));
        Assert.Equal(("Open", 1), await StateOfAsync(old));
    }

    [Fact]
    public async Task APersonOfOneSiteDoesNotGetTheWorkOfAnother()
    {
        var member = await TechnicianAsync();
        var here = await CreateAsync("Pump");
        var there = await CreateAsync("Door", await admin.AddFacilityAsync("SOUTH"));

        var answer = await AssignAsync(admin, member, (there, 1), (here, 1));

        Assert.Equal([(there, false, "work_order.wrong_target"), (here, true, null)], ResultsOf(answer));
        Assert.Equal(("Open", 1), await StateOfAsync(there));
    }

    [Fact]
    public async Task ATechnicianCannotUseTheBulkActions()
    {
        var technician = await SignInAsync("tech", Role.Technician);
        var member = await admin.MemberAsync($"tech@{organization.Slug}.test");
        var work = await CreateAsync("Pump");
        await AssignOneAsync(work, 1, member);

        var answer = await AssignAsync(technician, member, (work, 2));

        Assert.Equal([(work, false, "auth.forbidden")], ResultsOf(answer));
        Assert.Equal(("Assigned", 2), await StateOfAsync(work));
    }

    private static object[] Items(params (Guid Id, int Version)[] items) =>
        [.. items.Select(item => new { id = item.Id, version = item.Version })];

    private static List<(Guid Id, bool IsDone, string? Code)> ResultsOf(Answer answer) =>
        [.. answer.Body.EnumerateArray().Select(row => (
            row.GetProperty("id").GetGuid(), row.GetProperty("isDone").GetBoolean(), row.GetProperty("code").GetString()))];

    private static Task<Answer> AssignAsync(
        OrganizationClient person, Guid assignee, params (Guid Id, int Version)[] items) =>
        person.PostAsync("work-orders/bulk/assign", new { items = Items(items), assigneeId = assignee });

    private async Task AssignOneAsync(Guid id, int version, Guid assignee) => Assert.Equal(
        HttpStatusCode.OK,
        (await admin.PutAsync($"work-orders/{id}/assignment", new { version, assigneeId = assignee })).Status);

    private async Task<(string? Status, int Version)> StateOfAsync(Guid id)
    {
        var work = await admin.ReadAsync($"work-orders/{id}");
        return (work.GetProperty("status").GetString(), work.GetProperty("version").GetInt32());
    }

    private async Task<Guid> CreateAsync(string title, Guid? facility = null)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = facility ?? organization.FacilityId,
            workTypeId = workType,
            priority = "Medium",
            title,
            description = "What has to be done.",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    /// <summary>A technician of the first site only.</summary>
    private async Task<Guid> TechnicianAsync()
    {
        var email = $"local@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Technician);
        var member = await admin.MemberAsync(email);
        await LimitAsync(member);
        return member;
    }

    private Task<object?> LimitAsync(Guid member) => organization.ExecuteAsync(
        "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", organization.FacilityId, member);

    private async Task<OrganizationClient> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        await LimitAsync(await admin.MemberAsync(email));
        return new OrganizationClient(await api.SignInAsync(organization, email), organization);
    }
}
