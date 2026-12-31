using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with a pump, a technician and helpers to plan the maintenance of the pump.</summary>
public abstract class MaintenanceTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected const int Morning = 360;
    protected const int Noon = 720;
    protected const int Estimate = 45;
    private const string TechnicianName = "tech";

    protected static readonly (HttpStatusCode, string) Conflict = (HttpStatusCode.Conflict, "maintenance.conflict");

    protected static readonly (HttpStatusCode, string) WrongState = (HttpStatusCode.Conflict, "maintenance.wrong_state");

    private Guid assetCategory;

    /// <summary>The administrator, also after the clock moved.</summary>
    protected OrganizationClient Planner { get; private set; } = null!;

    protected OrganizationClient Technician { get; private set; } = null!;

    protected Guid Member { get; private set; }

    protected Guid Category { get; private set; }

    protected Guid Pump { get; private set; }

    protected DateOnly Today => DateOnly.FromDateTime(Api.Clock.GetUtcNow().UtcDateTime);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Planner = Admin;
        var person = await SignInAsync(TechnicianName, Role.Technician);
        (Technician, Member) = (person.Client, person.Member);
        Category = await AddCategoryAsync("Machines");
        assetCategory = (await Planner.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" })).Id;
        Pump = await AddAssetAsync("P-1");
    }

    protected static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    protected static DateTimeOffset At(DateOnly day, int minute = Morning) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddMinutes(minute);

    protected async Task<Guid> AddCategoryAsync(string name) =>
        (await Admin.PostAsync("request-categories", new { name, priority = "High" })).Id;

    protected async Task<Guid> AddAssetAsync(string code, Guid? facilityId = null)
    {
        var created = await Admin.PostAsync("assets", new
        {
            code,
            name = "Pump",
            categoryId = assetCategory,
            facilityId = facilityId ?? Organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    /// <summary>An asset at a site in Istanbul, where the day begins three hours before the one of UTC.</summary>
    protected async Task<Guid> AddIstanbulAssetAsync()
    {
        var site = await Admin.PostAsync(
            "locations", new { kind = "Facility", code = "IST", name = "Istanbul", timeZone = "Europe/Istanbul" });
        Assert.Equal(HttpStatusCode.Created, site.Status);
        return await AddAssetAsync("P-IST", site.Id);
    }

    /// <summary>The API has no way back into use, so the database puts the asset in or out of it.</summary>
    protected Task UseAssetAsync(Guid asset, bool isActive) =>
        Organization.ExecuteAsync("UPDATE org.assets SET is_active = $2 WHERE id = $1", asset, isActive);

    /// <summary>Every day at 06:00 UTC from tomorrow, by the technician.</summary>
    protected Terms Daily() => new(
        "Grease the pump", "Two strokes for each bearing.", WorkType, Category, "High", Estimate, Member, null, null,
        "Day", 1, Text(Today.AddDays(1)), null, Morning, "UTC", [], [], 0);

    protected async Task<Guid> DraftAsync(Terms terms, Guid? asset = null)
    {
        var created = await Planner.PostAsync("maintenance-plans", new { assetId = asset ?? Pump, terms });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    protected async Task<Guid> PlanAsync(Terms terms, Guid? asset = null)
    {
        var id = await DraftAsync(terms, asset);
        var published = await StepAsync(id, "publish");
        Assert.Equal(HttpStatusCode.OK, published.Status);
        return id;
    }

    protected static string? CodeOf(Answer answer, string field)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Body.GetProperty("errors").GetProperty(field)[0].GetString();
    }

    protected Task<JsonElement> ReadPlanAsync(Guid id) => Planner.ReadAsync($"maintenance-plans/{id}");

    protected async Task<Answer> StepAsync(Guid id, string step, string? reason = null)
    {
        var version = (await ReadPlanAsync(id)).GetProperty("version").GetInt32();
        return await Planner.PostAsync($"maintenance-plans/{id}/{step}", new { version, reason });
    }

    protected async Task<Answer> ChangeAsync(Guid id, Terms terms, string? reason = "The season changed.")
    {
        var version = (await ReadPlanAsync(id)).GetProperty("version").GetInt32();
        return await Planner.PutAsync($"maintenance-plans/{id}", new { version, reason, terms });
    }

    protected async Task<Answer> MoveAsync(Guid id, DateOnly period, DateOnly day, int minute = Morning)
    {
        var version = (await ReadPlanAsync(id)).GetProperty("version").GetInt32();
        return await Planner.PostAsync(
            $"maintenance-plans/{id}/occurrences/{Text(period)}/reschedule",
            new { version, dueOn = Text(day), localMinute = minute, reason = "The hall is closed." });
    }

    protected async Task<IReadOnlyList<JsonElement>> OccurrencesAsync(DateOnly from, DateOnly to, string filter = "") =>
        ItemsOf(await Planner.ReadAsync(
            $"maintenance-occurrences?from={Text(from)}&to={Text(to)}&pageSize=100{filter}"));

    /// <summary>The work of a plan, by its period.</summary>
    protected async Task<IReadOnlyList<Guid>> WorkOfAsync(Guid plan) => (Guid[])(await Organization.ExecuteAsync(
        "SELECT coalesce(array_agg(work_order_id ORDER BY period_on), '{}') FROM org.maintenance_occurrences "
        + "WHERE plan_id = $1 AND work_order_id IS NOT NULL", plan))!;

    /// <summary>Sessions do not last that long, so the people sign in again.</summary>
    protected async Task GoToAsync(DateTimeOffset time)
    {
        Api.Clock.Advance(time - Api.Clock.GetUtcNow());
        Admin = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        Planner = Admin;
        Technician = new OrganizationClient(
            await Api.SignInAsync(Organization, EmailOf(TechnicianName)), Organization);
    }

    /// <param name="failures">How many plans the worker cannot handle.</param>
    protected async Task SweepAsync(int failures = 0)
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<MaintenanceSweep>().RunAsync(Token);
        var failed = logs.Lines.Where(line => line.Contains("could not be made", StringComparison.Ordinal)).ToList();
        Assert.True(failed.Count == failures, string.Join('\n', failed));
    }

    /// <summary>
    /// Delivers the waiting events, as the worker does beside its sweeps. Only then people have their notifications.
    /// The events of every organization are taken, so the class of the test runs alone.
    /// </summary>
    protected async Task DeliverAsync(Action<IServiceCollection>? replace = null)
    {
        await using var worker = CreateWorker(replace);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    protected async Task GiveTypeAsync(Guid work, string key) => await Organization.ExecuteAsync(
        "UPDATE org.work_orders SET work_type_id = (SELECT id FROM org.work_types WHERE tenant_id = $2 AND key = $3) "
        + "WHERE id = $1", work, Organization.Id, key);

    /// <summary>Copies a published plan without its records, an hour earlier for the worker.</summary>
    protected Task CopyPlanAsync(Guid plan, int count, string timeZone) => Organization.ExecuteAsync(
        """
        WITH copies AS MATERIALIZED (SELECT gen_random_uuid() AS id FROM generate_series(1, $2)),
        plans AS (
            INSERT INTO org.maintenance_plans
            SELECT (jsonb_populate_record(plan, jsonb_build_object(
                'id', copies.id, 'next_at', plan.next_at - interval '1 hour'))).*
            FROM org.maintenance_plans AS plan, copies WHERE plan.id = $1)
        INSERT INTO org.maintenance_plan_revisions
        SELECT (jsonb_populate_record(revision, jsonb_build_object(
            'id', gen_random_uuid(), 'plan_id', copies.id, 'time_zone', $3::text))).*
        FROM org.maintenance_plan_revisions AS revision, copies WHERE revision.plan_id = $1
        """, plan, count, timeZone);

    /// <summary>Whoever needs a number of this organization has to wait, also in a test around New Year.</summary>
    protected async Task HoldNumbersAsync(Npgsql.NpgsqlConnection blocker)
    {
        ArgumentNullException.ThrowIfNull(blocker);
        await using var hold = new Npgsql.NpgsqlCommand(
            "INSERT INTO org.work_order_counters AS counter (tenant_id, year, last) "
            + "SELECT $1, year, 1 FROM generate_series($2, $2 + 2) AS year "
            + "ON CONFLICT (tenant_id, year) DO UPDATE SET last = counter.last", blocker);
        hold.Parameters.AddWithValue(Organization.Id);
        hold.Parameters.AddWithValue(Today.Year - 1);
        await hold.ExecuteNonQueryAsync(Token);
    }

    /// <summary>Waits until so many connections wait for this one, also behind each other.</summary>
    protected static async Task WaitForAsync(Npgsql.NpgsqlConnection blocker, int count = 1)
    {
        await using var search = new Npgsql.NpgsqlCommand(
            """
            WITH RECURSIVE waiting AS (
                SELECT pg_backend_pid() AS pid
                UNION
                SELECT other.pid FROM waiting
                JOIN pg_stat_activity AS other ON waiting.pid = ANY(pg_blocking_pids(other.pid)))
            SELECT count(*) > $1 FROM waiting
            """, blocker);
        search.Parameters.AddWithValue(count);
        // Inside a transaction the list of connections stays as it was first read, so a later connection would be missing.
        await using var forget = new Npgsql.NpgsqlCommand("SELECT pg_stat_clear_snapshot()", blocker);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!(bool)(await search.ExecuteScalarAsync(limit.Token))!)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);
            await forget.ExecuteNonQueryAsync(limit.Token);
        }
    }

    protected sealed record Terms(
        string Title, string Description, Guid WorkTypeId, Guid CategoryId, string Priority, int EstimateMinutes,
        Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId, string Unit, int Every, string StartsOn, string? EndsOn,
        int LocalMinute, string TimeZone, IReadOnlyList<int> Months, IReadOnlyList<string> SkippedDays, int WarningDays,
        Guid? ProcedureId = null);

    /// <param name="replace">Puts fakes in the place of outside services.</param>
    protected ServiceProvider CreateWorker(Action<IServiceCollection>? replace = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .AddOutboxProcessing();
        replace?.Invoke(services);
        return services.BuildServiceProvider(validateScopes: true);
    }
}
