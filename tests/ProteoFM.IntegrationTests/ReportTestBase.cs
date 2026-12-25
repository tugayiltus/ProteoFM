using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Work at a site whose day begins far from midnight in UTC, and the means to place it around that midnight.</summary>
public abstract class ReportTestBase(DatabaseFixture database) : SlaTestBase(database)
{
    /// <summary>The zone whose midnight is not near while the test runs. Their midnights are an hour apart.</summary>
    protected string Zone { get; } = DateTimeOffset.UtcNow.Hour == 9 ? "Pacific/Pago_Pago" : "Pacific/Kiritimati";

    protected DateTimeOffset Midnight
    {
        get
        {
            var local = TimeZoneInfo.ConvertTime(Now, TimeZoneInfo.FindSystemTimeZoneById(Zone));
            return new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
        }
    }

    protected async Task<Guid> AddSiteAsync(string code, string? timeZone = null)
    {
        var created = await Admin.PostAsync(
            "locations", new { kind = "Facility", code, name = code, timeZone = timeZone ?? Zone });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    protected async Task<Guid> AddWorkAsync(Guid facilityId, string title = "Pump", string priority = "Medium")
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId,
            workTypeId = WorkType,
            priority,
            title,
            description = "What has to be done.",
            assignment = new { },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    protected Task SetDueAsync(Guid id, DateTimeOffset dueAt) =>
        Organization.ExecuteAsync("UPDATE org.work_orders SET due_at = $2 WHERE id = $1", id, dueAt);

    /// <summary>Closes work at a moment that has passed.</summary>
    protected Task CloseAtAsync(Guid id, DateTimeOffset closedAt) => Organization.ExecuteAsync(
        "UPDATE org.work_orders SET status = 'Closed', created_at = $2 - interval '1 day', closed_at = $2 WHERE id = $1",
        id, closedAt);

    protected async Task<OrganizationClient> AddPersonAsync(string name, Role role)
    {
        var email = $"{name}@{Organization.Slug}.test";
        await Organization.AddMemberAsync(email, role);
        return new OrganizationClient(await Api.SignInAsync(Organization, email), Organization);
    }

    protected async Task ChangeRoleAsync(string name, Role role)
    {
        var member = await Admin.MemberAsync($"{name}@{Organization.Slug}.test");
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = $2 WHERE membership_id = $1", member, role.ToString());
    }

    /// <summary>One request that is rejected, one that its author withdraws and one that is approved and then cancelled.</summary>
    protected async Task<(Guid Rejected, Guid Withdrawn, Guid Cancelled)> EndRequestsAsync()
    {
        var category = await Admin.PostAsync("request-categories", new { name = "Heating", priority = "High" });
        var requester = await AddPersonAsync("author", Role.Requester);
        var ids = new List<Guid>();
        foreach (var title in new[] { "Rejected", "Withdrawn", "Cancelled" })
        {
            var sent = await requester.PostAsync("requests", new
            {
                facilityId = Organization.FacilityId,
                categoryId = category.Id,
                title,
                description = "The room stays cold.",
            });
            Assert.Equal(HttpStatusCode.Created, sent.Status);
            ids.Add(sent.Id);
        }

        Answer[] answers =
        [
            await MoveAsync(Admin, ids[0], "reject", version => new { version, reason = "Not ours." }),
            await requester.PostAsync($"requests/mine/{ids[1]}/cancel", new { version = 1 }),
            await MoveAsync(Admin, ids[2], "approve", version => new
            {
                version,
                workTypeId = WorkType,
                priority = "Low",
                assignment = new { },
            }),
            await MoveAsync(Admin, ids[2], "cancel", version => new { version, reason = "Not needed." }),
        ];
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        return (ids[0], ids[1], ids[2]);
    }

    protected static IEnumerable<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).Order();

    protected static int Number(JsonElement element, string name) => element.GetProperty(name).GetInt32();
}
