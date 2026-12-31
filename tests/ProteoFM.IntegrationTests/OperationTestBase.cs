using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Completed work with known times, for the tests of the operation views.</summary>
public abstract class OperationTestBase(DatabaseFixture database) : CostTestBase(database)
{
    protected DateTimeOffset Now => Api.Clock.GetUtcNow();

    protected async Task<Guid> AddWorkAsync(object? more = null) =>
        (await SucceedAsync(
            Admin.PostAsync("work-orders", Join(
                new
                {
                    facilityId = Organization.FacilityId,
                    workTypeId = WorkType,
                    priority = "Medium",
                    title = "Change the filters",
                    description = "Two filters.",
                    assignment = new { },
                },
                more)),
            HttpStatusCode.Created)).Id;

    /// <summary>Work that was entered two days before it was closed.</summary>
    protected async Task<Guid> AddClosedAsync(DateTimeOffset? closedAt = null, object? more = null)
    {
        var work = await AddWorkAsync(more);
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Closed', created_at = $2 - interval '2 days', closed_at = $2 WHERE id = $1",
            work, closedAt ?? Now.AddHours(-1));
        return work;
    }

    /// <summary>A second site, with a clock of its own.</summary>
    protected async Task<Guid> AddSiteAsync(string timeZone, string code = "FAR") =>
        (await SucceedAsync(
            Admin.PostAsync("locations", new { kind = "Facility", code, name = code, timeZone }), HttpStatusCode.Created)).Id;

    protected Task PlaceAsync(Guid work, DateTimeOffset createdAt) =>
        Organization.ExecuteAsync("UPDATE org.work_orders SET created_at = $2 WHERE id = $1", work, createdAt);

    /// <summary>Gives works to a person. Whoever only sees work, and does not plan it, sees their own.</summary>
    protected Task GiveWorkAsync(Guid member, params Guid[] works) => Organization.ExecuteAsync(
        "UPDATE org.work_orders SET assignee_id = $1, status = CASE status WHEN 'Open' THEN 'Assigned' ELSE status END "
        + "WHERE id = ANY($2)", member, works);

    protected Task EstimateAsync(Guid work, int minutes) =>
        Organization.ExecuteAsync("UPDATE org.work_orders SET estimate_minutes = $2 WHERE id = $1", work, minutes);

    /// <summary>A finished entry of the work itself, without the rules for whoever enters it.</summary>
    /// <param name="ago">How many minutes before now it began.</param>
    protected Task SpendAsync(Guid work, Guid member, int minutes, int ago = 600) =>
        SpendAtAsync(work, member, Now.AddMinutes(-ago), minutes);

    protected Task SpendAtAsync(Guid work, Guid member, DateTimeOffset start, int minutes) => Organization.ExecuteAsync(
        """
        INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at, ended_at, minutes)
        SELECT $1, gen_random_uuid(), $2, user_id, 'Timer', $4, $4 + make_interval(mins => $5), $5
        FROM identity.memberships WHERE id = $3
        """,
        Organization.Id, work, member, start, minutes);
}
