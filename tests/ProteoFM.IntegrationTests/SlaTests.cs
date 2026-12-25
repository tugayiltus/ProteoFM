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
public sealed class SlaTests(DatabaseFixture database) : IAsyncLifetime
{
    private const int MinutesOfDay = 24 * 60;

    /// <summary>The database keeps microseconds, the clock is finer.</summary>
    private static readonly TimeSpan Rounding = TimeSpan.FromMilliseconds(1);

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private OrganizationClient technician = null!;
    private Guid member;
    private Guid workType;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => api.Clock.GetUtcNow();

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
        var email = $"tech@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Technician);
        technician = new OrganizationClient(await api.SignInAsync(organization, email), organization);
        member = await admin.MemberAsync(email);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task WorkWithoutAPolicyHasNoTargetAlsoWhenOneIsPublishedLater()
    {
        var id = await CreateAsync();
        await PublishAsync();

        await MoveAsync(admin, id, "assignment", version => new { version, assigneeId = member });

        Assert.Equal(JsonValueKind.Null, (await ReadAsync(id)).GetProperty("sla").ValueKind);
    }

    [Fact]
    public async Task ARequestStartsWithThePriorityOfItsCategoryAndTheDecisionIsTheResponse()
    {
        await PublishAsync();
        var category = (await admin.PostAsync(
            "request-categories",
            new { name = "Water", priority = "High", requiresPhoto = false, requiresClosureCode = false })).Id;
        var start = Now;
        var asked = await technician.PostAsync("requests", new
        {
            facilityId = organization.FacilityId,
            categoryId = category,
            title = "Leak",
            description = "Water on the floor.",
        });
        Assert.Equal(HttpStatusCode.Created, asked.Status);
        var id = asked.Id;
        Same(start.AddMinutes(30), await TimeAsync(id, "response_due_at"));
        api.Clock.Advance(TimeSpan.FromMinutes(20));

        var approved = await MoveAsync(admin, id, "approve", version => new
        {
            version,
            priority = "Medium",
            workTypeId = workType,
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
        api.Clock.Advance(TimeSpan.FromMinutes(61));
        Assert.True((await ReadAsync(id)).GetProperty("sla").GetProperty("isResponseLate").GetBoolean());

        await MoveAsync(admin, id, "assignment", version => new { version, assigneeId = member });

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Same(start.AddMinutes(60), sla.GetProperty("responseDueAt"));
        Same(start.AddMinutes(61), sla.GetProperty("respondedAt"));
        Assert.True(sla.GetProperty("isResponseLate").GetBoolean());
        Assert.False(sla.GetProperty("isResolutionLate").GetBoolean());

        // Only the first one counts, whatever happens to the work later.
        api.Clock.Advance(TimeSpan.FromMinutes(5));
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
        api.Clock.Advance(TimeSpan.FromMinutes(10));

        await UpdateAsync(id, "High", null);

        Same(start.AddMinutes(120), (await ReadAsync(id)).GetProperty("sla").GetProperty("resolutionDueAt"));
        var history = await admin.ReadAsync($"work-orders/{id}/history");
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
        var calendar = await PublishAsync(facilityId: organization.FacilityId, resolution: 5);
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
        var id = await CreateAsync(member);
        var start = Now;
        await MoveAsync(technician, id, "start", version => new { version });
        var target = start.AddMinutes(660);
        Same(target, (await ReadAsync(id)).GetProperty("sla").GetProperty("resolutionDueAt"));

        await MoveAsync(technician, id, "hold", version => new { version, reason = "Access" });
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(id)).GetProperty("sla").GetProperty("pausedAt").ValueKind);
        await MoveAsync(technician, id, "resume", version => new { version });

        await MoveAsync(technician, id, "hold", version => new { version, reason = "Parts" });
        Same(start, (await ReadAsync(id)).GetProperty("sla").GetProperty("pausedAt"));
        api.Clock.Advance(TimeSpan.FromHours(2));
        await MoveAsync(technician, id, "resume", version => new { version });

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Assert.Equal(JsonValueKind.Null, sla.GetProperty("pausedAt").ValueKind);
        Same(target.AddHours(1), sla.GetProperty("resolutionDueAt"));
    }

    [Fact]
    public async Task PostponedWorkStopsTheClockUntilTheWorkerBringsItBack()
    {
        await PublishAsync();
        var start = Now;
        var id = await CreateAsync();
        var until = start.AddHours(2);
        await MoveAsync(admin, id, "postpone", version => new { version, until });
        Same(start, (await ReadAsync(id)).GetProperty("sla").GetProperty("pausedAt"));
        api.Clock.Advance(TimeSpan.FromHours(2));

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
        var id = await CreateAsync(member);
        await DeliverAsync(id);
        api.Clock.Advance(TimeSpan.FromMinutes(minutes));

        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(admin, id, "close", version => new { version })).Status);

        var sla = (await ReadAsync(id)).GetProperty("sla");
        Assert.Equal(isLate, sla.GetProperty("isResolutionLate").GetBoolean());
        Same(Now, sla.GetProperty("endedAt"));
    }

    [Fact]
    public async Task ReopeningBeginsANewPeriodAndLeavesTheOldOneAsItIs()
    {
        await PublishAsync();
        var id = await CreateAsync(member);
        await DeliverAsync(id);
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        await MoveAsync(admin, id, "close", version => new { version });
        var old = await OldPeriodAsync(id);
        api.Clock.Advance(TimeSpan.FromMinutes(7));

        await MoveAsync(admin, id, "reopen", version => new { version, reason = "It drips again." });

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

        await MoveAsync(admin, id, "cancel", version => new { version, reason = "Not needed." });

        Assert.Equal("Cancelled", await organization.ExecuteAsync(
            "SELECT outcome FROM org.sla_periods WHERE work_order_id = $1 AND ended_at IS NOT NULL", id));
    }

    [Fact]
    public async Task TheDatabaseRefusesASecondOpenPeriod()
    {
        await PublishAsync();
        var id = await CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => organization.ExecuteAsync(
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
        await MoveAsync(admin, id, "cancel", version => new { version, reason = "Not needed." });
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        tenant.Parameters.AddWithValue(organization.Id.ToString());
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

        var found = await admin.ReadAsync($"work-orders?dueFrom={before}&dueTo={after}");
        var none = await admin.ReadAsync($"work-orders?dueTo={before}");

        Assert.Equal(id, Assert.Single(found.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(0, none.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task APublishedPolicyStaysAsItIsAndHasAtMostOneDraft()
    {
        var calendar = await PublishAsync();
        var published = (await admin.ReadAsync("sla/policies")).GetProperty("items")[0];
        var id = published.GetProperty("id").GetGuid();
        var version = published.GetProperty("version").GetInt32();

        Assert.Equal(
            (HttpStatusCode.Conflict, "sla_policy.published"),
            Of(await admin.PutAsync($"sla/policies/{id}", Policy(calendar, null, 5, version))));
        Assert.Equal(
            (HttpStatusCode.Conflict, "sla_policy.published"), Of(await admin.DeleteAsync($"sla/policies/{id}?version={version}")));

        var draft = await admin.PostAsync("sla/policies", Policy(calendar, null, 5));
        Assert.Equal(HttpStatusCode.Created, draft.Status);
        Assert.Equal(2, draft.Body.GetProperty("number").GetInt32());
        Assert.Equal(
            (HttpStatusCode.Conflict, "sla_policy.draft_exists"),
            Of(await admin.PostAsync("sla/policies", Policy(calendar, null, 5))));
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsync($"sla/policies/{draft.Id}", Policy(calendar, null, 6, 1))).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"sla/policies/{draft.Id}?version=2")).Status);
    }

    [Fact]
    public async Task APolicyNeedsAPublishedCalendarAndSoundTargets()
    {
        var draft = (await admin.PostAsync("sla/calendars", Calendar(null))).Id;
        var missing = await admin.PostAsync("sla/policies", Policy(draft, null, 5));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), Of(missing));

        var sound = new { priority = "Low", responseMinutes = 1, resolutionMinutes = 2 };
        foreach (var targets in new[] { new[] { sound, sound }, [sound with { responseMinutes = 3 }] })
        {
            var wrong = await admin.PostAsync(
                "sla/policies", new { calendarSeriesId = draft, targets, pausingReasons = Array.Empty<string>() });
            Assert.Equal(HttpStatusCode.BadRequest, wrong.Status);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync("sla/policies")).Status);
    }

    private static (HttpStatusCode, string?) Of(Answer answer) =>
        (answer.Status, answer.Body.GetProperty("code").GetString());

    private static void Same(DateTimeOffset expected, JsonElement actual) => Same(expected, actual.GetDateTimeOffset());

    private static void Same(DateTimeOffset expected, DateTimeOffset actual) => Assert.Equal(expected, actual, Rounding);

    private static object Calendar(int? gap)
    {
        var periods = gap is { } start
            ? new[] { (From: 0, To: start), (From: start + 60, To: MinutesOfDay) }.Where(row => row.From < row.To)
            : [(From: 0, To: MinutesOfDay)];
        return new
        {
            name = "Always",
            timeZone = "UTC",
            hours = Enum.GetNames<DayOfWeek>().SelectMany(
                day => periods.Select(row => new { day, fromMinute = row.From, toMinute = row.To })),
            holidays = Array.Empty<string>(),
        };
    }

    private static object Policy(Guid calendar, Guid? facilityId, int resolution, int? version = null) => new
    {
        version,
        facilityId,
        calendarSeriesId = calendar,
        targets = new[]
        {
            new { priority = "Medium", responseMinutes = Math.Min(60, resolution), resolutionMinutes = resolution },
            new { priority = "High", responseMinutes = 30, resolutionMinutes = 120 },
        },
        pausingReasons = new[] { "Parts" },
    };

    /// <returns>The calendar of the policy.</returns>
    private async Task<Guid> PublishAsync(
        Guid? calendar = null, Guid? facilityId = null, int resolution = 240, int? gap = null)
    {
        if (calendar is null)
        {
            calendar = (await admin.PostAsync("sla/calendars", Calendar(gap))).Id;
            Assert.Equal(
                HttpStatusCode.OK, (await admin.PostAsync($"sla/calendars/{calendar}/publish", new { version = 1 })).Status);
        }

        var policy = await admin.PostAsync("sla/policies", Policy(calendar.Value, facilityId, resolution));
        Assert.Equal(HttpStatusCode.Created, policy.Status);
        Assert.Equal(
            HttpStatusCode.OK, (await admin.PostAsync($"sla/policies/{policy.Id}/publish", new { version = 1 })).Status);
        return calendar.Value;
    }

    private async Task DeliverAsync(Guid id)
    {
        await MoveAsync(technician, id, "start", version => new { version });
        Assert.Equal(
            HttpStatusCode.OK,
            (await MoveAsync(technician, id, "submit", version => new { version, solution = "New seal." })).Status);
    }

    private async Task<Answer> MoveAsync(OrganizationClient person, Guid id, string step, Func<int, object> body)
    {
        var version = (int)(await organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", id))!;
        return step == "assignment"
            ? await person.PutAsync($"work-orders/{id}/{step}", body(version))
            : await person.PostAsync($"work-orders/{id}/{step}", body(version));
    }

    private async Task UpdateAsync(Guid id, string priority, DateTimeOffset? dueAt)
    {
        var version = (await ReadAsync(id)).GetProperty("version").GetInt32();
        var changed = await admin.PutAsync($"work-orders/{id}", new
        {
            version,
            workTypeId = workType,
            priority,
            title = "Pump",
            description = "What has to be done.",
            dueAt,
        });
        Assert.Equal(HttpStatusCode.OK, changed.Status);
    }

    private Task<JsonElement> ReadAsync(Guid id) => admin.ReadAsync($"work-orders/{id}");

    private async Task<JsonElement> ListedDueAsync(Guid id) => (await admin.ReadAsync("work-orders"))
        .GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id).GetProperty("dueAt");

    private async Task<DateTimeOffset> TimeAsync(Guid id, string column) => new(
        (DateTime)(await organization.ExecuteAsync(
            $"SELECT {column} FROM org.sla_periods WHERE work_order_id = $1", id))!);

    private async Task<string> OldPeriodAsync(Guid id) => (string)(await organization.ExecuteAsync(
        "SELECT to_jsonb(row)::text FROM org.sla_periods row WHERE work_order_id = $1 AND ended_at IS NOT NULL", id))!;

    private async Task<Guid> CreateAsync(Guid? assigneeId = null)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = organization.FacilityId,
            workTypeId = workType,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            assignment = new { assigneeId },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task SweepAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<DueSweep>().RunAsync(Token);
        var failures = logs.Lines.Where(line => line.Contains("could not be handled", StringComparison.Ordinal)).ToList();
        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }
}
