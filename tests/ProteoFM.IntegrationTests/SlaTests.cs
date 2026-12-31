using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due work of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class SlaTests(DatabaseFixture database) : SlaTestBase(database)
{
    [Fact]
    public async Task WorkWithoutAPolicyHasNoTargetAlsoWhenOneIsPublishedLater()
    {
        var id = await CreateAsync();
        await PublishAsync();

        await MoveAsync(Admin, id, "assignment", version => new { version, assigneeId = Member });

        Assert.Equal(JsonValueKind.Null, (await ReadAsync(id)).GetProperty("sla").ValueKind);
    }

    [Fact]
    public async Task ARequestStartsWithThePriorityOfItsCategoryAndTheDecisionIsTheResponse()
    {
        await PublishAsync();
        var category = (await Admin.PostAsync(
            "request-categories",
            new { name = "Water", priority = "High", requiresPhoto = false, requiresClosureCode = false })).Id;
        var start = Now;
        var asked = await Technician.PostAsync("requests", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category,
            title = "Leak",
            description = "Water on the floor.",
        });
        Assert.Equal(HttpStatusCode.Created, asked.Status);
        var id = asked.Id;
        Same(start.AddMinutes(30), await TimeAsync(id, "response_due_at"));
        Api.Clock.Advance(TimeSpan.FromMinutes(20));

        var approved = await MoveAsync(Admin, id, "approve", version => new
        {
            version,
            priority = "Medium",
            workTypeId = WorkType,
            assignment = new { },
        });

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        var sla = (await ReadAsync(id)).GetProperty("sla");
        Same(start.AddMinutes(20), sla.GetProperty("respondedAt"));
        // Measured with the target that people saw until the decision. The resolution follows the new priority.
        Same(start.AddMinutes(30), sla.GetProperty("responseDueAt"));
        Same(start.AddMinutes(240), sla.GetProperty("resolutionDueAt"));
        Assert.False(sla.GetProperty("isResponseLate").GetBoolean());
    }

    [Fact]
    public async Task PlannedWorkIsAnsweredWithItsFirstPerson()
    {
        await PublishAsync();
        var start = Now;
        var id = await CreateAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        Assert.True((await ReadAsync(id)).GetProperty("sla").GetProperty("isResponseLate").GetBoolean());

        await MoveAsync(Admin, id, "assignment", version => new { version, assigneeId = Member });

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Same(start.AddMinutes(60), sla.GetProperty("responseDueAt"));
        Same(start.AddMinutes(61), sla.GetProperty("respondedAt"));
        Assert.True(sla.GetProperty("isResponseLate").GetBoolean());
        Assert.False(sla.GetProperty("isResolutionLate").GetBoolean());

        // Only the first one counts, whatever happens to the work later.
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await UpdateAsync(id, "High", null);
        Same(start.AddMinutes(61), (await ReadAsync(id)).GetProperty("sla").GetProperty("respondedAt"));
    }

    [Fact]
    public async Task AManualDueDateHidesTheTargetAndItsRemovalBringsItBack()
    {
        await PublishAsync();
        var target = Now.AddMinutes(240);
        var id = await CreateAsync();
        Same(target, await ListedDueAsync(id));
        var manual = Now.AddDays(3);

        await UpdateAsync(id, "Medium", manual);

        Same(manual, await ListedDueAsync(id));
        Same(target, (await ReadAsync(id)).GetProperty("sla").GetProperty("resolutionDueAt"));

        await UpdateAsync(id, "Medium", null);

        Same(target, await ListedDueAsync(id));
    }

    [Fact]
    public async Task ANewPriorityUsesThePolicyOfTheStartAndIsRecorded()
    {
        var calendar = await PublishAsync();
        var start = Now;
        var id = await CreateAsync();
        await PublishAsync(calendar, resolution: 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(10));

        await UpdateAsync(id, "High", null);

        Same(start.AddMinutes(120), (await ReadAsync(id)).GetProperty("sla").GetProperty("resolutionDueAt"));
        var history = await Admin.ReadAsync($"work-orders/{id}/history");
        Assert.Contains(
            history.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("action").GetString() == "sla.recalculated");

        // The new version holds for new work only.
        var later = await CreateAsync();
        Same(Now.AddMinutes(1), (await ReadAsync(later)).GetProperty("sla").GetProperty("resolutionDueAt"));
    }

    [Fact]
    public async Task ThePolicyOfTheFacilityGoesBeforeTheOneOfTheOrganization()
    {
        var calendar = await PublishAsync(facilityId: Organization.FacilityId, resolution: 5);
        await PublishAsync(calendar, resolution: 9);

        var id = await CreateAsync();

        Same(Now.AddMinutes(5), (await ReadAsync(id)).GetProperty("sla").GetProperty("resolutionDueAt"));
    }

    [Fact]
    public async Task OnlyAPausingReasonStopsTheClockAndOnlyWorkingTimeIsAdded()
    {
        // One hour without work begins with the next full hour.
        var gap = (Now.UtcDateTime.Hour + 1) % 24 * 60;
        await PublishAsync(gap: gap, resolution: 600);
        var id = await CreateAsync(Member);
        var start = Now;
        await MoveAsync(Technician, id, "start", version => new { version });
        var target = start.AddMinutes(660);
        Same(target, (await ReadAsync(id)).GetProperty("sla").GetProperty("resolutionDueAt"));

        await MoveAsync(Technician, id, "hold", version => new { version, reason = "Access" });
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(id)).GetProperty("sla").GetProperty("pausedAt").ValueKind);
        await MoveAsync(Technician, id, "resume", version => new { version });

        await MoveAsync(Technician, id, "hold", version => new { version, reason = "Parts" });
        Same(start, (await ReadAsync(id)).GetProperty("sla").GetProperty("pausedAt"));
        Api.Clock.Advance(TimeSpan.FromHours(2));
        await MoveAsync(Technician, id, "resume", version => new { version });

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Assert.Equal(JsonValueKind.Null, sla.GetProperty("pausedAt").ValueKind);
        Same(target.AddHours(1), sla.GetProperty("resolutionDueAt"));
    }

    [Fact]
    public async Task ThePauseInTheViewGrowsWhileTheClockOfTheServiceLevelStands()
    {
        await PublishAsync(resolution: 600);
        var id = await CreateAsync(Member);
        await MoveAsync(Technician, id, "start", version => new { version });
        await MoveAsync(Technician, id, "hold", version => new { version, reason = "Parts" });
        var pausedAt = Now;

        Assert.Equal((0m, 0m), await PauseAsync());
        Api.Clock.Advance(TimeSpan.FromHours(2));

        Same(pausedAt, (await ReadAsync(id)).GetProperty("sla").GetProperty("pausedAt"));
        Assert.Equal((120m, 120m), await PauseAsync());

        async Task<(decimal?, decimal?)> PauseAsync()
        {
            var row = Assert.Single((await Admin.OperationAsync("A13")).Rows);
            return (row.Value("PausedMinutes"), row.Value("TotalWaitingMinutes"));
        }
    }

    [Fact]
    public async Task PostponedWorkStopsTheClockUntilTheWorkerBringsItBack()
    {
        await PublishAsync();
        var start = Now;
        var id = await CreateAsync();
        var until = start.AddHours(2);
        await MoveAsync(Admin, id, "postpone", version => new { version, until });
        Same(start, (await ReadAsync(id)).GetProperty("sla").GetProperty("pausedAt"));
        Api.Clock.Advance(TimeSpan.FromHours(2));

        await SweepAsync();

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Assert.Equal(JsonValueKind.Null, sla.GetProperty("pausedAt").ValueKind);
        Same(start.AddMinutes(240 + 120), sla.GetProperty("resolutionDueAt"));
        Same(start.AddMinutes(60 + 120), sla.GetProperty("responseDueAt"));
        Assert.False(sla.GetProperty("isResponseLate").GetBoolean());
    }

    [Theory]
    [InlineData(240, false)]
    [InlineData(241, true)]
    public async Task ClosingAtTheTargetIsInTimeAndAMinuteLaterIsNot(int minutes, bool isLate)
    {
        await PublishAsync();
        var id = await CreateAsync(Member);
        await DeliverAsync(id);
        Api.Clock.Advance(TimeSpan.FromMinutes(minutes));

        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(Admin, id, "close", version => new { version })).Status);

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Assert.Equal(isLate, sla.GetProperty("isResolutionLate").GetBoolean());
        Same(Now, sla.GetProperty("endedAt"));
    }

    [Theory]
    [InlineData(60, false)]
    [InlineData(61, true)]
    public async Task WorkOfSixtyMinutesIsLateFromTheFirstExceededMinute(int minutes, bool isLate)
    {
        await PublishAsync(resolution: 60);
        var id = await CreateAsync(Member);

        Api.Clock.Advance(TimeSpan.FromMinutes(minutes));

        Assert.Equal(isLate, (await ReadAsync(id)).GetProperty("sla").GetProperty("isResolutionLate").GetBoolean());
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.sla_periods WHERE work_order_id = $1", id));
    }

    [Fact]
    public async Task ReopeningBeginsANewPeriodAndLeavesTheOldOneAsItIs()
    {
        await PublishAsync();
        var id = await CreateAsync(Member);
        await DeliverAsync(id);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await MoveAsync(Admin, id, "close", version => new { version });
        var old = await OldPeriodAsync(id);
        Api.Clock.Advance(TimeSpan.FromMinutes(7));

        await MoveAsync(Admin, id, "reopen", version => new { version, reason = "It drips again." });

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Same(Now, sla.GetProperty("startedAt"));
        Same(Now.AddMinutes(240), sla.GetProperty("resolutionDueAt"));
        Assert.Equal(JsonValueKind.Null, sla.GetProperty("responseDueAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, sla.GetProperty("endedAt").ValueKind);
        await UpdateAsync(id, "High", null);
        Assert.Equal(old, await OldPeriodAsync(id));
    }

    [Fact]
    public async Task ACancellationEndsThePeriodAsCancelled()
    {
        await PublishAsync();
        var id = await CreateAsync();

        await MoveAsync(Admin, id, "cancel", version => new { version, reason = "Not needed." });

        Assert.Equal("Cancelled", await Organization.ExecuteAsync(
            "SELECT outcome FROM org.sla_periods WHERE work_order_id = $1 AND ended_at IS NOT NULL", id));
    }

    [Fact]
    public async Task TheDatabaseRefusesASecondOpenPeriod()
    {
        await PublishAsync();
        var id = await CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(
            """
            INSERT INTO org.sla_periods (id, tenant_id, work_order_id, policy_id, calendar_id, started_at, is_reopened,
                priority, paused_time)
            SELECT gen_random_uuid(), tenant_id, work_order_id, policy_id, calendar_id, started_at, is_reopened,
                priority, paused_time FROM org.sla_periods WHERE work_order_id = $1
            """,
            id));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
    }

    [Fact]
    public async Task TheDatabaseKeepsPublishedPoliciesAndEndedPeriods()
    {
        await PublishAsync();
        var id = await CreateAsync();
        await MoveAsync(Admin, id, "cancel", version => new { version, reason = "Not needed." });
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        tenant.Parameters.AddWithValue(Organization.Id.ToString());
        await tenant.ExecuteNonQueryAsync(Token);
        await using var policy = new NpgsqlCommand("UPDATE org.sla_policies SET targets = '[]'", connection);
        await using var deletion = new NpgsqlCommand("DELETE FROM org.sla_policies", connection);
        await using var period = new NpgsqlCommand("UPDATE org.sla_periods SET ended_at = now()", connection);

        Assert.Equal(0, await policy.ExecuteNonQueryAsync(Token));
        Assert.Equal(0, await deletion.ExecuteNonQueryAsync(Token));
        Assert.Equal(0, await period.ExecuteNonQueryAsync(Token));
    }

    [Fact]
    public async Task TheListFindsWorkByItsTarget()
    {
        await PublishAsync();
        var id = await CreateAsync();
        var before = Uri.EscapeDataString(Now.AddMinutes(239).ToString("O"));
        var after = Uri.EscapeDataString(Now.AddMinutes(241).ToString("O"));

        var found = await Admin.ReadAsync($"work-orders?dueFrom={before}&dueTo={after}");
        var none = await Admin.ReadAsync($"work-orders?dueTo={before}");

        Assert.Equal(id, Assert.Single(found.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(0, none.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task APublishedPolicyStaysAsItIsAndHasAtMostOneDraft()
    {
        var calendar = await PublishAsync();
        var published = (await Admin.ReadAsync("sla/policies")).GetProperty("items")[0];
        var id = published.GetProperty("id").GetGuid();
        var version = published.GetProperty("version").GetInt32();

        Assert.Equal(
            (HttpStatusCode.Conflict, "sla_policy.published"),
            Of(await Admin.PutAsync($"sla/policies/{id}", Policy(calendar, null, 5, version))));
        Assert.Equal(
            (HttpStatusCode.Conflict, "sla_policy.published"), Of(await Admin.DeleteAsync($"sla/policies/{id}?version={version}")));

        var draft = await Admin.PostAsync("sla/policies", Policy(calendar, null, 5));
        Assert.Equal(HttpStatusCode.Created, draft.Status);
        Assert.Equal(2, draft.Body.GetProperty("number").GetInt32());
        Assert.Equal(
            (HttpStatusCode.Conflict, "sla_policy.draft_exists"),
            Of(await Admin.PostAsync("sla/policies", Policy(calendar, null, 5))));
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync($"sla/policies/{draft.Id}", Policy(calendar, null, 6, 1))).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"sla/policies/{draft.Id}?version=2")).Status);
    }

    [Fact]
    public async Task APolicyNeedsAPublishedCalendarAndSoundTargets()
    {
        var draft = (await Admin.PostAsync("sla/calendars", Calendar(null))).Id;
        var missing = await Admin.PostAsync("sla/policies", Policy(draft, null, 5));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), Of(missing));

        var sound = new { priority = "Low", responseMinutes = 1, resolutionMinutes = 2 };
        foreach (var targets in new[] { new[] { sound, sound }, [sound with { responseMinutes = 3 }] })
        {
            var wrong = await Admin.PostAsync(
                "sla/policies", new { calendarSeriesId = draft, targets, pausingReasons = Array.Empty<string>() });
            Assert.Equal(HttpStatusCode.BadRequest, wrong.Status);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await Technician.GetAsync("sla/policies")).Status);
    }

    private async Task<JsonElement> ListedDueAsync(Guid id) => (await Admin.ReadAsync("work-orders"))
        .GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id).GetProperty("dueAt");

    private async Task<DateTimeOffset> TimeAsync(Guid id, string column) => new(
        (DateTime)(await Organization.ExecuteAsync(
            $"SELECT {column} FROM org.sla_periods WHERE work_order_id = $1", id))!);

    private async Task<string> OldPeriodAsync(Guid id) => (string)(await Organization.ExecuteAsync(
        "SELECT to_jsonb(row)::text FROM org.sla_periods row WHERE work_order_id = $1 AND ended_at IS NOT NULL", id))!;
}
